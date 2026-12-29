using KotoList.Core.Abstractions;
using KotoList.Core.Domain;
using KotoList.Core.Import;
using KotoList.Core.Models;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Graph.Models;
using Microsoft.Identity.Client;
using Microsoft.Kiota.Abstractions;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace KotoList.Import.MsTodo;

/// <summary>Microsoft To Do からの取り込み（設計書 9 章）。</summary>
/// <remarks>
/// <list type="bullet">
/// <item>To Do の既定のリスト（「タスク」）は、ことリストの既定のリストに取り込む。
/// ほかのリストは、初めてなら新しいリストを作り、前に取り込んだことがあれば同じリストに取り込む。</item>
/// <item>前に取り込んだタスク（同じ SourceId）は、<see cref="ImportOptions.OnDuplicate"/> に従ってスキップか上書きをする。
/// 上書きするときは内容（タイトル、メモ、完了、重要、期限、リマインダー、繰り返し、ステップ）だけを変え、
/// ことリストで変えたリストや並び順、「今日の予定」はそのままにする。</item>
/// <item>プレビューでは未完了のタスクだけを読み、完了済みは取り込むときに読む（何千件にもなることがあるため）。</item>
/// <item>リストごとに保存する。キャンセルしたときは、それまでに保存したリストは残る。</item>
/// <item>リマインダーの予約し直しは、呼び出す側で行う（TaskService.RescheduleRemindersAsync）。</item>
/// </list>
/// </remarks>
public sealed partial class MsTodoImporter(
    IMsTodoSource source,
    IImportRepository store,
    ITaskListRepository lists,
    ITaskItemRepository items,
    ILocalChangeGate gate,
    MsTodoImportSettings settings,
    ILogger<MsTodoImporter> logger) : ITaskImporter
{
    /// <summary>同時に読むリストの数。</summary>
    private const int MaxParallelLists = 4;

    // プレビューで読み込んだ内容。続けて取り込むときに、もう一度読み込まずに使う
    private IReadOnlyList<TodoTaskList>? cachedLists;
    private Dictionary<string, IReadOnlyList<TodoTask>> cachedOpenTasks = [];

    public async Task<ImportPreview> PreviewAsync(IProgress<int>? progress, CancellationToken ct = default)
    {
        EnsureReady();
        var stopwatch = Stopwatch.StartNew();

        cachedOpenTasks = [];
        cachedLists = await CallSourceAsync(() => source.GetListsAsync(ct)).ConfigureAwait(false);
        var targetLists = cachedLists.Where(l => !string.IsNullOrEmpty(l.Id)).ToList();

        // 完了済みは何千件にもなることがあるので、ここでは未完了だけを読む（完了済みは取り込むときに読む）
        var counter = new LoadCounter(count => progress?.Report(count));
        foreach (var (listId, tasks) in await LoadTasksAsync(targetLists.Select(l => l.Id!), MsTodoTaskFilter.Open, counter, ct).ConfigureAwait(false))
        {
            cachedOpenTasks[listId] = tasks;
        }

        var previews = targetLists
            .Select(l => new ImportListPreview(l.Id!, l.DisplayName ?? "", cachedOpenTasks[l.Id!].Count, IsDefaultList(l)))
            .ToList();

        // 前に取り込んだタスクがあれば、重なったときの扱いを選んでもらう（完了済みは読んでいないので、ことリストの側で数える）
        var alreadyImported = (await store.GetTasksBySourceAsync(TaskSources.MicrosoftToDo, ct).ConfigureAwait(false))
            .Count(t => t.SourceId is not null);

        // タスク本文などの個人情報はログに書かない（設計書 11 章）
        LogPreview(logger, previews.Count, previews.Sum(p => p.OpenTaskCount), alreadyImported, stopwatch.ElapsedMilliseconds);
        return new ImportPreview(previews, alreadyImported);
    }

    public async Task<ImportResult> ImportAsync(ImportOptions options, IProgress<ImportProgress>? progress, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        EnsureReady();

        cachedLists ??= await CallSourceAsync(() => source.GetListsAsync(ct)).ConfigureAwait(false);
        var selected = cachedLists
            .Where(l => !string.IsNullOrEmpty(l.Id) && options.ListSourceIds.Contains(l.Id))
            .ToList();

        // まだ読んでいないタスク（完了済み、プレビューで読んでいない未完了）を先に読み込んで、全体の件数を出す
        var counter = new LoadCounter(count => progress?.Report(new ImportProgress(0, 0, null, count)));
        var missingOpen = selected.Select(l => l.Id!).Where(id => !cachedOpenTasks.ContainsKey(id)).ToList();
        foreach (var (listId, tasks) in await LoadTasksAsync(missingOpen, MsTodoTaskFilter.Open, counter, ct).ConfigureAwait(false))
        {
            cachedOpenTasks[listId] = tasks;
        }

        var completed = options.IncludeCompleted
            ? (await LoadTasksAsync(selected.Select(l => l.Id!), MsTodoTaskFilter.Completed, counter, ct).ConfigureAwait(false))
                .ToDictionary(x => x.ListId, x => x.Tasks, StringComparer.Ordinal)
            : [];

        var work = new List<(TodoTaskList List, List<TodoTask> Tasks)>();
        foreach (var list in selected)
        {
            var tasks = cachedOpenTasks[list.Id!]
                .Concat(completed.GetValueOrDefault(list.Id!) ?? [])
                .Where(t => !string.IsNullOrEmpty(t.Id))
                // To Do と同じく、新しいものを上に並べる
                .OrderByDescending(t => t.CreatedDateTime)
                .ToList();
            work.Add((list, tasks));
        }

        // ことリストの今のデータを読んでから保存し終わるまで、ほかの変更（MCP サーバーを含む）を待たせる。To Do との通信は、ここまでに済んでいる
        var result = await gate.RunExclusiveAsync(() => SaveAsync(work, options, progress, ct), ct).ConfigureAwait(false);

        // 次の取り込みでは、To Do の最新の内容を読み込み直す
        cachedLists = null;
        cachedOpenTasks = [];
        return result;
    }

    /// <summary>読み込んだ To Do のタスクを、リストごとに保存する。</summary>
    private async Task<ImportResult> SaveAsync(
        IReadOnlyList<(TodoTaskList List, List<TodoTask> Tasks)> work,
        ImportOptions options,
        IProgress<ImportProgress>? progress,
        CancellationToken ct)
    {
        var total = work.Sum(w => w.Tasks.Count);
        var allLists = await lists.GetAllAsync(ct).ConfigureAwait(false);
        var defaultList = allLists.FirstOrDefault(l => l.IsDefault)
            ?? throw new InvalidOperationException("既定のリストがありません。");
        var importedLists = (await store.GetListsBySourceAsync(TaskSources.MicrosoftToDo, ct).ConfigureAwait(false))
            .Where(l => l.SourceId is not null)
            .ToDictionary(l => l.SourceId!, StringComparer.Ordinal);
        var importedTasks = (await store.GetTasksBySourceAsync(TaskSources.MicrosoftToDo, ct).ConfigureAwait(false))
            .Where(t => t.SourceId is not null)
            .GroupBy(t => t.SourceId!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var lastListKey = allLists.Select(l => l.SortKey).Where(SortKeyGenerator.IsValid).Order(StringComparer.Ordinal).LastOrDefault();
        var warnings = new List<ImportWarning>();
        int processed = 0, importedTaskCount = 0, skipped = 0, createdListCount = 0;

        foreach (var (sourceList, tasks) in work)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new ImportProgress(processed, total, sourceList.DisplayName));

            // 取り込み先のリスト
            var newLists = new List<TaskList>();
            TaskList target;
            if (IsDefaultList(sourceList))
            {
                target = defaultList;
            }
            else if (importedLists.TryGetValue(sourceList.Id!, out var existingList))
            {
                target = existingList;
            }
            else
            {
                lastListKey = SortKeyGenerator.After(lastListKey);
                target = new TaskList
                {
                    // 2 台の PC で同じリストを取り込んでも同じ ID になるよう、To Do の ID から決める（同期の形式 3.7）
                    Id = DeterministicId.ForImportedList(TaskSources.MicrosoftToDo, sourceList.Id!),
                    Name = string.IsNullOrWhiteSpace(sourceList.DisplayName) ? "To Do" : sourceList.DisplayName.Trim(),
                    SortKey = lastListKey,
                    Source = TaskSources.MicrosoftToDo,
                    SourceId = sourceList.Id,
                };
                newLists.Add(target);
                importedLists[sourceList.Id!] = target;
                createdListCount++;
            }

            // 新しいタスクは、リストの末尾に追加する
            var lastTaskKey = newLists.Count > 0
                ? null
                : (await items.GetByListAsync(target.Id, ct).ConfigureAwait(false))
                    .Select(t => t.SortKey).Where(SortKeyGenerator.IsValid).Order(StringComparer.Ordinal).LastOrDefault();

            var batchTasks = new List<TaskItem>();
            var batchSteps = new List<TaskStep>();
            var replaceSteps = new List<Guid>();
            foreach (var task in tasks)
            {
                processed++;
                if (importedTasks.TryGetValue(task.Id!, out var existing))
                {
                    if (options.OnDuplicate == DuplicateHandling.Skip)
                    {
                        skipped++;
                        continue;
                    }

                    var updated = MsTodoMapper.ToTaskItem(task, existing.ListId, existing.SortKey, settings.TimeZone, warnings);
                    CopyContent(updated, existing);
                    batchTasks.Add(existing);
                    replaceSteps.Add(existing.Id);
                    AddSteps(task, existing.Id, batchSteps);
                }
                else
                {
                    lastTaskKey = SortKeyGenerator.After(lastTaskKey);
                    var item = MsTodoMapper.ToTaskItem(task, target.Id, lastTaskKey, settings.TimeZone, warnings);
                    batchTasks.Add(item);
                    importedTasks[task.Id!] = item;
                    AddSteps(task, item.Id, batchSteps);
                }

                importedTaskCount++;
            }

            await store.SaveAsync(new ImportBatch(newLists, batchTasks, batchSteps, replaceSteps), ct).ConfigureAwait(false);
        }

        progress?.Report(new ImportProgress(processed, total, null));
        LogImported(logger, createdListCount, importedTaskCount, skipped, warnings.Count);
        return new ImportResult(createdListCount, importedTaskCount, skipped, warnings);
    }

    private static bool IsDefaultList(TodoTaskList list) => list.WellknownListName == WellknownListName.DefaultList;

    /// <summary>上書きするとき、取り込み元の内容だけを写す（リスト、並び順、「今日の予定」は変えない）。</summary>
    private static void CopyContent(TaskItem from, TaskItem to)
    {
        to.Title = from.Title;
        to.Note = from.Note;
        to.IsCompleted = from.IsCompleted;
        to.CompletedAt = from.CompletedAt;

        // 完了でなくなったら、その場に残している印も外す（完了のままなら、ことリストでの表示はそのまま）
        to.StaysInPlace &= to.IsCompleted;
        to.IsImportant = from.IsImportant;
        to.DueDate = from.DueDate;
        to.ReminderAt = from.ReminderAt;
        to.Recurrence = from.Recurrence;
    }

    private static void AddSteps(TodoTask task, Guid taskId, List<TaskStep> steps)
    {
        string? lastKey = null;
        foreach (var checklistItem in task.ChecklistItems ?? [])
        {
            lastKey = SortKeyGenerator.After(lastKey);
            steps.Add(MsTodoMapper.ToStep(checklistItem, taskId, lastKey));
        }
    }

    /// <summary>
    /// いくつかのリストを並行して読む（サインインは先にリストを読んだときに済んでいる。スロットリングは Graph SDK が再試行する）。
    /// 結果は、渡したリストの順に返す。
    /// </summary>
    private async Task<(string ListId, IReadOnlyList<TodoTask> Tasks)[]> LoadTasksAsync(
        IEnumerable<string> listIds,
        MsTodoTaskFilter filter,
        IProgress<int> pageLoaded,
        CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(MaxParallelLists);
        return await Task.WhenAll(listIds.Select(async listId =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var tasks = await CallSourceAsync(() => source.GetTasksAsync(listId, filter, pageLoaded, ct)).ConfigureAwait(false);
                return (listId, tasks);
            }
            finally
            {
                gate.Release();
            }
        })).ConfigureAwait(false);
    }

    private void EnsureReady()
    {
        if (!settings.IsEnabled)
        {
            throw new InvalidOperationException("To Do からの取り込みは無効になっています。");
        }

        if (string.IsNullOrWhiteSpace(settings.ClientId))
        {
            throw new ImportException(ImportErrorKind.NotConfigured);
        }
    }

    /// <summary>To Do への問い合わせで起きた例外を、画面に出す理由ごとの <see cref="ImportException"/> にする。</summary>
    private async Task<T> CallSourceAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (MsalClientException ex) when (ex.ErrorCode == MsalError.AuthenticationCanceledError)
        {
            throw Fail(ImportErrorKind.SignInCanceled, ex);
        }
        catch (MsalException ex)
        {
            throw Fail(ImportErrorKind.SignInFailed, ex);
        }
        catch (HttpRequestException ex)
        {
            throw Fail(ImportErrorKind.ConnectionFailed, ex);
        }
        catch (ApiException ex)
        {
            throw Fail(ImportErrorKind.ServiceError, ex);
        }
    }

    private ImportException Fail(ImportErrorKind kind, Exception ex)
    {
        // 例外のメッセージにはアカウント名などが入ることがあるので、種類とエラー コードだけを記録する（設計書 11 章）
        LogFailed(logger, kind, ex.GetType().Name, ex.HResult, DescribeErrorCode(ex));
        return new ImportException(kind, ex);
    }

    /// <summary>
    /// 原因を調べるためのエラー コード（MSAL の ErrorCode、Entra の AADSTS 番号、HTTP の状態コード）。
    /// どれもアカウントを特定する情報は含まない。
    /// </summary>
    internal static string DescribeErrorCode(Exception ex)
    {
        var parts = new List<string>();
        if (ex is MsalException msal && !string.IsNullOrEmpty(msal.ErrorCode))
        {
            parts.Add(msal.ErrorCode);
        }

        if (ex is MsalServiceException service)
        {
            if (AadstsCode().Match(service.Message) is { Success: true } m)
            {
                parts.Add(m.Value);
            }

            if (service.StatusCode != 0)
            {
                parts.Add($"HTTP {service.StatusCode}");
            }
        }
        else if (ex is ApiException api && api.ResponseStatusCode != 0)
        {
            parts.Add($"HTTP {api.ResponseStatusCode}");
        }

        return parts.Count == 0 ? "-" : string.Join(", ", parts);
    }

    [GeneratedRegex(@"AADSTS\d+")]
    private static partial Regex AadstsCode();

    [LoggerMessage(Level = LogLevel.Information, Message = "To Do のプレビュー: リスト {ListCount} 件、タスク {TaskCount} 件（取り込み済み {AlreadyImported} 件）、{ElapsedMs} ms")]
    private static partial void LogPreview(ILogger logger, int listCount, int taskCount, int alreadyImported, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "To Do から取り込みました: 新しいリスト {ListCount} 件、タスク {TaskCount} 件、スキップ {Skipped} 件、警告 {Warnings} 件")]
    private static partial void LogImported(ILogger logger, int listCount, int taskCount, int skipped, int warnings);

    [LoggerMessage(Level = LogLevel.Warning, Message = "To Do の取り込みに失敗しました: {Kind}（{ExceptionType}, 0x{HResult:X8}, {ErrorCode}）")]
    private static partial void LogFailed(ILogger logger, ImportErrorKind kind, string exceptionType, int hResult, string errorCode);

    /// <summary>並行して読んだタスクの数を足し合わせて、それまでの合計を知らせる。</summary>
    private sealed class LoadCounter(Action<int> report) : IProgress<int>
    {
        private int total;

        public void Report(int value) => report(Interlocked.Add(ref total, value));
    }
}
