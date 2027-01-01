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
    ToolContext context,
    ITaskListRepository lists,
    ITaskItemRepository items,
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
        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        var all = await lists.GetAllAsync(ct).ConfigureAwait(false);
        var open = await context.CountOpenTasksAsync(ct).ConfigureAwait(false);
        LogCompleted(logger, "list_lists", all.Count, ToolContext.ElapsedMs(started));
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

        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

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
        var ordered = smartList == SmartListKind.Completed ? found : InScreenOrder(found, includeCompleted);
        var result = ToResult(ordered, limit, smartList is null ? null : await GetListNamesAsync(ct).ConfigureAwait(false));
        LogCompleted(logger, "list_tasks", result.Tasks.Count, ToolContext.ElapsedMs(started));
        return result;
    }

    [McpServerTool(Name = "search_tasks", Title = "Search tasks", ReadOnly = true, OpenWorld = false)]
    [Description("Searches all lists for tasks whose title, note or step titles contain the text. If completedMatches is returned, that many completed tasks also match; search again with includeCompleted: true to get them.")]
    public async Task<TasksResult> SearchTasksAsync(
        [Description("Text to search for (partial match; not split into words).")] string query,
        [Description("Whether to include completed tasks. Set it to true to find a task to reopen.")] bool includeCompleted = false,
        [Description(LimitDescription)] int limit = DefaultLimit,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        CheckLimit(limit);
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new McpException(Messages.EmptyQuery);
        }

        ToolContext.CheckLength(query, ToolContext.MaximumTextLength);

        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        var found = await items.SearchAsync(query, ct).ConfigureAwait(false);
        var result = ToResult(InScreenOrder(found, includeCompleted), limit, await GetListNamesAsync(ct).ConfigureAwait(false));
        if (!includeCompleted && found.Count(t => t.IsCompleted) is > 0 and var completed)
        {
            result = result with { CompletedMatches = completed };
        }

        LogCompleted(logger, "search_tasks", result.Tasks.Count, ToolContext.ElapsedMs(started));
        return result;
    }

    [McpServerTool(Name = "get_task", Title = "Get task details", ReadOnly = true, OpenWorld = false)]
    [Description("Gets everything about one task: note, due date, reminder, recurrence and steps.")]
    public async Task<TaskDetail> GetTaskAsync(
        [Description("ID of a task from list_tasks or search_tasks.")] string taskId,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        if (!Guid.TryParse(taskId, out var id))
        {
            throw new McpException(Messages.TaskNotFound);
        }

        var detail = await context.GetDetailAsync(id, ct).ConfigureAwait(false);
        LogCompleted(logger, "get_task", 1, ToolContext.ElapsedMs(started));
        return detail;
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

    private async Task<Dictionary<Guid, string>> GetListNamesAsync(CancellationToken ct) =>
        (await lists.GetAllAsync(ct).ConfigureAwait(false)).ToDictionary(l => l.Id, l => l.Name);

    /// <param name="listNames">タスクに付けるリストの名前。null なら付けない。</param>
    private TasksResult ToResult(IEnumerable<TaskItem> found, int limit, Dictionary<Guid, string>? listNames)
    {
        var all = found.ToList();
        var today = clock.Today;
        return new([.. all.Take(limit).Select(t => TaskSummary.From(t, today, listNames?.GetValueOrDefault(t.ListId)))], all.Count, Math.Max(0, all.Count - limit));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Tool}: {Count} 件、{ElapsedMs} ミリ秒")]
    private static partial void LogCompleted(ILogger logger, string tool, int count, long elapsedMs);
}
