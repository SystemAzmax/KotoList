using System.ComponentModel;
using System.Diagnostics;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace KotoList.Mcp.Tools;

/// <summary>
/// 読むツール（設計メモ 5 章）。ツールの説明は AI が読むので英語で書く。
/// タスクの題名やメモはログに書かない。
/// </summary>
[McpServerToolType]
public sealed partial class ReadTools(
    ILocalDatabaseReadiness database,
    ITaskListRepository lists,
    ITaskItemRepository items,
    ITaskStepRepository steps,
    IClock clock,
    ILogger<ReadTools> logger)
{
    /// <summary><c>limit</c> の既定の値。</summary>
    public const int DefaultLimit = 50;

    /// <summary><c>limit</c> に指定できる最大の値。</summary>
    public const int MaximumLimit = 1000;

    private const string LimitDescription = "Maximum number of tasks to return (1-1000). 'remaining' in the result tells how many were left out.";

    [McpServerTool(Name = "list_lists", Title = "Get lists", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the user's task lists in KotoList, in display order, with the number of open (not completed) tasks in each.")]
    public async Task<ListsResult> ListListsAsync(CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        await EnsureReadyAsync(ct).ConfigureAwait(false);

        var all = await lists.GetAllAsync(ct).ConfigureAwait(false);
        var open = (await items.GetSmartListAsync(SmartListKind.All, clock.Today, ct).ConfigureAwait(false))
            .Where(t => !t.IsCompleted)
            .CountBy(t => t.ListId)
            .ToDictionary();
        LogCompleted(logger, "list_lists", all.Count, ElapsedMs(started));
        return new([.. all.Select(l => new ListInfo(l.Id, l.Name, l.Emoji, l.IsDefault, open.GetValueOrDefault(l.Id)))]);
    }

    [McpServerTool(Name = "list_tasks", Title = "Get tasks in a list", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the tasks in one list or one smart list, in the same order as the KotoList app. Specify exactly one of listId and smartList. Use get_task for notes, steps, reminders and recurrence.")]
    public async Task<TasksResult> ListTasksAsync(
        [Description("ID of a list from list_lists.")] string? listId = null,
        [Description("Smart list across all lists. myDay: added to My Day today. important: starred. planned: has a due date, earliest first. all: every open task. completed: completed tasks, newest first.")] SmartListKind? smartList = null,
        [Description("Whether to include completed tasks. In important, planned and all, only the completed tasks that the app still shows in place are included. The completed smart list always returns completed tasks.")] bool includeCompleted = false,
        [Description(LimitDescription)] int limit = DefaultLimit,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        CheckLimit(limit);
        if (string.IsNullOrWhiteSpace(listId) == (smartList is null))
        {
            throw new McpException(Messages.SpecifyOneList);
        }

        await EnsureReadyAsync(ct).ConfigureAwait(false);

        IReadOnlyList<TaskItem> found;
        if (smartList is { } kind)
        {
            found = await items.GetSmartListAsync(kind, clock.Today, ct).ConfigureAwait(false);
        }
        else
        {
            if (!Guid.TryParse(listId, out var id) || await lists.GetAsync(id, ct).ConfigureAwait(false) is null)
            {
                throw new McpException(Messages.ListNotFound);
            }

            found = await items.GetByListAsync(id, ct).ConfigureAwait(false);
        }

        // 「完了済み」は、画面でも完了した順のまま並ぶ
        var result = smartList == SmartListKind.Completed
            ? ToResult(found, limit)
            : ToResult(InScreenOrder(found, includeCompleted), limit);
        LogCompleted(logger, "list_tasks", result.Tasks.Count, ElapsedMs(started));
        return result;
    }

    [McpServerTool(Name = "search_tasks", Title = "Search tasks", ReadOnly = true, OpenWorld = false)]
    [Description("Searches all lists for tasks whose title, note or step titles contain the text.")]
    public async Task<TasksResult> SearchTasksAsync(
        [Description("Text to search for (partial match; not split into words).")] string query,
        [Description("Whether to include completed tasks.")] bool includeCompleted = false,
        [Description(LimitDescription)] int limit = DefaultLimit,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        CheckLimit(limit);
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new McpException(Messages.EmptyQuery);
        }

        await EnsureReadyAsync(ct).ConfigureAwait(false);

        var found = await items.SearchAsync(query, ct).ConfigureAwait(false);
        var result = ToResult(InScreenOrder(found, includeCompleted), limit);
        LogCompleted(logger, "search_tasks", result.Tasks.Count, ElapsedMs(started));
        return result;
    }

    [McpServerTool(Name = "get_task", Title = "Get task details", ReadOnly = true, OpenWorld = false)]
    [Description("Gets everything about one task: note, due date, reminder, recurrence and steps.")]
    public async Task<TaskDetail> GetTaskAsync(
        [Description("ID of a task from list_tasks or search_tasks.")] string taskId,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        await EnsureReadyAsync(ct).ConfigureAwait(false);

        if (!Guid.TryParse(taskId, out var id) || await items.GetAsync(id, ct).ConfigureAwait(false) is not { } item)
        {
            throw new McpException(Messages.TaskNotFound);
        }

        var list = await lists.GetAsync(item.ListId, ct).ConfigureAwait(false);
        var itemSteps = await steps.GetByTaskAsync(id, ct).ConfigureAwait(false);
        LogCompleted(logger, "get_task", 1, ElapsedMs(started));
        return new(
            item.Id,
            item.ListId,
            list?.Name,
            item.Title,
            item.Note,
            item.DueDate,
            item.ReminderAt?.ToLocalTime(),
            item.Recurrence is { } rule ? RecurrenceInfo.From(rule) : null,
            item.IsImportant,
            item.MyDayDate == clock.Today,
            item.IsCompleted,
            item.CompletedAt?.ToLocalTime(),
            item.CreatedAt.ToLocalTime(),
            item.UpdatedAt.ToLocalTime(),
            [.. itemSteps.Select(s => new StepInfo(s.Id, s.Title, s.IsCompleted))]);
    }

    /// <summary>
    /// 画面と同じ順にする。完了済みに移したタスクは後ろに回し、その場に残しているものは動かさない（MainViewModel の一覧と同じ）。
    /// </summary>
    private static IEnumerable<TaskItem> InScreenOrder(IReadOnlyList<TaskItem> found, bool includeCompleted) =>
        includeCompleted
            ? found.OrderBy(t => t.IsCompleted && !t.StaysInPlace)
            : found.Where(t => !t.IsCompleted);

    private static void CheckLimit(int limit)
    {
        if (limit is < 1 or > MaximumLimit)
        {
            throw new McpException(Messages.InvalidLimit(MaximumLimit));
        }
    }

    private static long ElapsedMs(long started) => (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    private TasksResult ToResult(IEnumerable<TaskItem> found, int limit)
    {
        var all = found.ToList();
        var today = clock.Today;
        return new([.. all.Take(limit).Select(t => TaskSummary.From(t, today))], all.Count, Math.Max(0, all.Count - limit));
    }

    /// <summary>サーバーを動かしたままアプリが更新されることもあるので、ツールが呼ばれるたびに確かめる。</summary>
    private async Task EnsureReadyAsync(CancellationToken ct)
    {
        if (!await database.IsReadyAsync(ct).ConfigureAwait(false))
        {
            throw new McpException(Messages.DatabaseNotReady);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Tool}: {Count} 件、{ElapsedMs} ミリ秒")]
    private static partial void LogCompleted(ILogger logger, string tool, int count, long elapsedMs);
}
