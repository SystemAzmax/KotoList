using KotoList.Core.Abstractions;
using KotoList.Core.Domain;
using KotoList.Core.Import;
using KotoList.Core.Models;
using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;
using Microsoft.Graph.Models;
using Microsoft.Identity.Client;
using Microsoft.Kiota.Abstractions;
using GraphTaskStatus = Microsoft.Graph.Models.TaskStatus;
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
/// <item>リストごとに保存する。キャンセルしたときは、それまでに保存したリストは残る。</item>
/// <item>リマインダーの予約し直しは、呼び出す側で行う（TaskService.RescheduleRemindersAsync）。</item>
/// </list>
/// </remarks>
public sealed partial class MsTodoImporter(
    IMsTodoSource source,
    IImportRepository store,
    ITaskListRepository lists,
    ITaskItemRepository items,
    MsTodoImportSettings settings,
    ILogger<MsTodoImporter> logger) : ITaskImporter
{
    // プレビューで読み込んだ内容。続けて取り込むときに、もう一度読み込まずに使う
    private IReadOnlyList<TodoTaskList>? cachedLists;
    private Dictionary<string, IReadOnlyList<TodoTask>> cachedTasks = [];

    public async Task<ImportPreview> PreviewAsync(CancellationToken ct = default)
    {
        EnsureReady();

        cachedTasks = [];
        cachedLists = await CallSourceAsync(() => source.GetListsAsync(ct)).ConfigureAwait(false);

        var previews = new List<ImportListPreview>(cachedLists.Count);
        var sourceTaskIds = new List<string>();
        foreach (var list in cachedLists)
        {
            if (string.IsNullOrEmpty(list.Id))
            {
                continue;
            }

            var tasks = await GetTasksAsync(list.Id, ct).ConfigureAwait(false);
            sourceTaskIds.AddRange(tasks.Select(t => t.Id).OfType<string>());
            previews.Add(new ImportListPreview(
                list.Id,
                list.DisplayName ?? "",
                tasks.Count,
                tasks.Count(t => t.Status == GraphTaskStatus.Completed),
                IsDefaultList(list)));
        }

        var imported = (await store.GetTasksBySourceAsync(TaskSources.MicrosoftToDo, ct).ConfigureAwait(false))
            .Select(t => t.SourceId)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var alreadyImported = sourceTaskIds.Count(imported.Contains);

        // タスク本文などの個人情報はログに書かない（設計書 11 章）
        LogPreview(logger, previews.Count, previews.Sum(p => p.TaskCount), alreadyImported);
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

        // 取り込むタスクを先に読み込んで、全体の件数を出す
        var work = new List<(TodoTaskList List, List<TodoTask> Tasks)>();
        foreach (var list in selected)
        {
            var tasks = (await GetTasksAsync(list.Id!, ct).ConfigureAwait(false))
                .Where(t => !string.IsNullOrEmpty(t.Id))
                .Where(t => options.IncludeCompleted || t.Status != GraphTaskStatus.Completed)
                // To Do と同じく、新しいものを上に並べる
                .OrderByDescending(t => t.CreatedDateTime)
                .ToList();
            work.Add((list, tasks));
        }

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

        // 次の取り込みでは、To Do の最新の内容を読み込み直す
        cachedLists = null;
        cachedTasks = [];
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

    private async Task<IReadOnlyList<TodoTask>> GetTasksAsync(string listId, CancellationToken ct)
    {
        if (!cachedTasks.TryGetValue(listId, out var tasks))
        {
            tasks = await CallSourceAsync(() => source.GetTasksAsync(listId, ct)).ConfigureAwait(false);
            cachedTasks[listId] = tasks;
        }

        return tasks;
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

    [LoggerMessage(Level = LogLevel.Information, Message = "To Do のプレビュー: リスト {ListCount} 件、タスク {TaskCount} 件（取り込み済み {AlreadyImported} 件）")]
    private static partial void LogPreview(ILogger logger, int listCount, int taskCount, int alreadyImported);

    [LoggerMessage(Level = LogLevel.Information, Message = "To Do から取り込みました: 新しいリスト {ListCount} 件、タスク {TaskCount} 件、スキップ {Skipped} 件、警告 {Warnings} 件")]
    private static partial void LogImported(ILogger logger, int listCount, int taskCount, int skipped, int warnings);

    [LoggerMessage(Level = LogLevel.Warning, Message = "To Do の取り込みに失敗しました: {Kind}（{ExceptionType}, 0x{HResult:X8}, {ErrorCode}）")]
    private static partial void LogFailed(ILogger logger, ImportErrorKind kind, string exceptionType, int hResult, string errorCode);
}
