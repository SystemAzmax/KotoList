using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace KotoList.Mcp.Tools;

/// <summary>
/// 書くツール（設計メモ 5 章）。変更は必ず <see cref="TaskService"/> を通す。ツールの説明は AI が読むので英語で書く。
/// タスクの題名やメモはログに書かない。
/// </summary>
/// <remarks>
/// 引数を確かめ終わったら、書く処理は取り消さない（繰り返しの完了のように 2 回に分けて保存するものが、途中で止まらないように）。
/// 待つ時間の上限は <see cref="IDataLock"/> が決める。
/// </remarks>
[McpServerToolType]
public sealed partial class WriteTools(
    ToolContext context,
    TaskService tasks,
    ITaskListRepository lists,
    ITaskItemRepository items,
    IAppSettings settings,
    IClock clock,
    ILogger<WriteTools> logger)
{
    private const int MaximumInterval = 999;

    private const int MaximumNoteLength = 10_000;

    private const int MaximumStepCount = 100;

    private const string ListConfirmedDescription =
        "Set to true only after the user chose this list from several lists with the same name. Without it, the call fails and changes nothing when another list has the same name.";

    private const string ReminderDescription =
        "Date and time of the reminder notification in ISO 8601, such as 2027-01-15T09:00 (this PC's local time) or 2027-01-15T09:00+09:00. Must be in the future.";

    private static readonly string[] DateTimeFormats =
        ["yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];

    [McpServerTool(Name = "create_task", Title = "Create a task", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Creates a task at the end of a list and returns it. Tell the user which list it was added to (listName). Calling it twice creates two tasks. "
        + "If sameTitleTaskIds is returned, the list already had open tasks with the same title; tell the user, because the new task may be a duplicate.")]
    public async Task<TaskWriteResult> CreateTaskAsync(
        [Description("Title of the task.")] string title,
        [Description("ID of the list from list_lists. Omit only when the user did not name a list; the default list is used. If the named list does not exist, ask the user instead of omitting this.")] string? listId = null,
        [Description("Free text note.")] string? note = null,
        [Description("Due date (YYYY-MM-DD).")] DateOnly? dueDate = null,
        [Description(ReminderDescription)] string? reminderAt = null,
        [Description("Whether to star the task as important.")] bool important = false,
        [Description("Whether to add the task to My Day for today.")] bool myDay = false,
        [Description("How the task repeats. If there is no due date, it is set to today.")] RecurrenceInput? recurrence = null,
        [Description("Titles of the steps (subtasks), in order.")] IReadOnlyList<string>? steps = null,
        [Description(ListConfirmedDescription)] bool listConfirmed = false,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        RequireText(title);
        CheckNote(note);
        CheckStepCount(steps?.Count ?? 0);
        foreach (var step in steps ?? [])
        {
            RequireText(step);
        }

        var draft = new TaskDraft(title)
        {
            ListId = listId is null ? null : ParseId(listId, Messages.ListNotFound),
            Note = note,
            DueDate = dueDate,
            ReminderAt = ParseReminder(reminderAt),
            IsImportant = important,
            AddToMyDay = myDay,
            Recurrence = ToRule(recurrence),
            Steps = steps ?? [],
        };
        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        await CheckListNameIsUniqueAsync(draft.ListId, listConfirmed, ct).ConfigureAwait(false);

        // 既定のリストは、アプリが起動時に作る
        var item = await RunAsync(
            () => tasks.CreateTaskAsync(draft, CancellationToken.None),
            listId is null ? Messages.DatabaseNotReady : Messages.ListNotFound).ConfigureAwait(false);
        var result = await ToResultAsync("create_task", item.Id, started).ConfigureAwait(false);
        var sameTitle = (await items.GetByListAsync(item.ListId, CancellationToken.None).ConfigureAwait(false))
            .Where(t => t.Id != item.Id && !t.IsCompleted && IsSameName(t.Title, item.Title))
            .Select(t => t.Id).ToList();
        return result with { SameTitleTaskIds = sameTitle.Count == 0 ? null : sameTitle };
    }

    [McpServerTool(Name = "update_task", Title = "Change a task", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Changes only the specified fields of a task and returns the task. Use set_task_completed to complete it, and add_step or update_step for its steps.")]
    public async Task<TaskWriteResult> UpdateTaskAsync(
        [Description("ID of the task from list_tasks or search_tasks.")] string taskId,
        [Description("New title.")] string? title = null,
        [Description("ID of the list to move the task to. It goes to the end of that list.")] string? listId = null,
        [Description("New note. Replaces the whole note.")] string? note = null,
        [Description("New due date (YYYY-MM-DD).")] DateOnly? dueDate = null,
        [Description(ReminderDescription)] string? reminderAt = null,
        [Description("Whether the task is starred as important.")] bool? important = null,
        [Description("Whether the task is in My Day today.")] bool? myDay = null,
        [Description("How the task repeats. If there is no due date, it is set to today.")] RecurrenceInput? recurrence = null,
        [Description("Fields to empty. Clearing dueDate also removes the recurrence. A field can't be both set and cleared.")] IReadOnlyList<ClearableField>? clear = null,
        [Description(ListConfirmedDescription)] bool listConfirmed = false,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        var id = ParseId(taskId, Messages.TaskNotFound);
        if (title is not null)
        {
            RequireText(title);
        }

        CheckNote(note);
        var clearing = (clear ?? []).ToHashSet();
        if (title is null && listId is null && note is null && dueDate is null && reminderAt is null
            && important is null && myDay is null && recurrence is null && clearing.Count == 0)
        {
            throw new McpException(Messages.NothingToChange);
        }

        // 繰り返しには期限が要るので、期限を消しながら繰り返しを付けることもできない
        if ((clearing.Contains(ClearableField.Note) && note is not null)
            || (clearing.Contains(ClearableField.DueDate) && (dueDate is not null || recurrence is not null))
            || (clearing.Contains(ClearableField.ReminderAt) && reminderAt is not null)
            || (clearing.Contains(ClearableField.Recurrence) && recurrence is not null))
        {
            throw new McpException(Messages.SetAndClear);
        }

        var edit = new TaskEdit
        {
            Title = title,
            ListId = listId is null ? null : ParseId(listId, Messages.ListNotFound),
            Note = note,
            DueDate = dueDate,
            ReminderAt = ParseReminder(reminderAt),
            IsImportant = important,
            InMyDay = myDay,
            Recurrence = ToRule(recurrence),
            Clear = clearing.Aggregate(TaskClearFields.None, (all, field) => all | ToFlag(field)),
        };
        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        var before = await items.GetAsync(id, ct).ConfigureAwait(false) ?? throw new McpException(Messages.TaskNotFound);
        if (edit.ListId != before.ListId)
        {
            await CheckListNameIsUniqueAsync(edit.ListId, listConfirmed, ct).ConfigureAwait(false);
        }

        await RunAsync(
            () => tasks.EditTaskAsync(id, edit, CancellationToken.None),
            listId is null ? Messages.TaskNotFound : Messages.ListNotFound).ConfigureAwait(false);

        var recurrenceRemoved = before.Recurrence is not null
            && clearing.Contains(ClearableField.DueDate) && !clearing.Contains(ClearableField.Recurrence);
        return await ToResultAsync("update_task", id, started, recurrenceRemoved: recurrenceRemoved ? true : null).ConfigureAwait(false);
    }

    [McpServerTool(Name = "set_task_completed", Title = "Complete or reopen a task", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Marks a task as completed or not completed. Completing a repeating task creates its next occurrence, which is returned as nextOccurrence. "
        + "To reopen a task, find it with search_tasks and includeCompleted: true. "
        + "If the returned task has staysInPlace: true, it is completed but still shown in its original place, not in the Completed section of its list; tell the user that.")]
    public async Task<TaskWriteResult> SetTaskCompletedAsync(
        [Description("ID of the task from list_tasks or search_tasks.")] string taskId,
        [Description("true to complete the task, false to reopen it.")] bool completed,
        [Description("Set to true only when the user asked to move the task to Completed (完了済み). It also moves a task that is already completed but stays in place. Omit to follow the app's setting. Has no effect when completed is false.")] bool moveToCompleted = false,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        var id = ParseId(taskId, Messages.TaskNotFound);
        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        // 完了にしたタスクをその場に残すかは、画面で完了にしたときと同じく、アプリの設定に合わせる
        var next = await RunAsync(
            () => completed && moveToCompleted
                ? tasks.CompleteAndMoveAsync(id, CancellationToken.None)
                : tasks.SetCompletedAsync(id, completed, staysInPlace: !settings.MoveCompletedTasksImmediately, CancellationToken.None),
            Messages.TaskNotFound).ConfigureAwait(false);
        return await ToResultAsync(
            "set_task_completed", id, started, next is null ? null : TaskSummary.From(next, clock.Today)).ConfigureAwait(false);
    }

    [McpServerTool(Name = "add_step", Title = "Add a step", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Adds a step (subtask) to the end of a task's steps and returns the task.")]
    public async Task<TaskWriteResult> AddStepAsync(
        [Description("ID of the task from list_tasks or search_tasks.")] string taskId,
        [Description("Title of the step.")] string title,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        var id = ParseId(taskId, Messages.TaskNotFound);
        RequireText(title);
        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        CheckStepCount((await context.GetDetailAsync(id, ct).ConfigureAwait(false)).Steps.Count + 1);
        await RunAsync(() => tasks.AddStepAsync(id, title, CancellationToken.None), Messages.TaskNotFound).ConfigureAwait(false);
        return await ToResultAsync("add_step", id, started).ConfigureAwait(false);
    }

    [McpServerTool(Name = "update_step", Title = "Change a step", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Changes the title or the completed state of a step and returns the task it belongs to.")]
    public async Task<TaskWriteResult> UpdateStepAsync(
        [Description("ID of the step from get_task.")] string stepId,
        [Description("New title.")] string? title = null,
        [Description("Whether the step is completed.")] bool? completed = null,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        var id = ParseId(stepId, Messages.StepNotFound);
        if (title is null && completed is null)
        {
            throw new McpException(Messages.NothingToChange);
        }

        if (title is not null)
        {
            RequireText(title);
        }

        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        var step = await RunAsync(
            () => tasks.EditStepAsync(id, title, completed, CancellationToken.None), Messages.StepNotFound).ConfigureAwait(false);
        return await ToResultAsync("update_step", step.TaskId, started).ConfigureAwait(false);
    }

    [McpServerTool(Name = "create_list", Title = "Create a list", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Creates a list after the existing lists and returns it. Check list_lists first, because calling it twice creates two lists. "
        + "If sameNameListIds is returned, there were already lists with the same name; tell the user.")]
    public async Task<ListWriteResult> CreateListAsync(
        [Description("Name of the list.")] string name,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        RequireText(name);
        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        var list = await RunAsync(() => tasks.CreateListAsync(name, CancellationToken.None), Messages.ListNotFound).ConfigureAwait(false);
        var sameName = await GetSameNameListIdsAsync(list).ConfigureAwait(false);
        LogCompleted(logger, "create_list", ToolContext.ElapsedMs(started));
        return new(new(list.Id, list.Name, list.Emoji, list.IsDefault, 0), sameName);
    }

    [McpServerTool(Name = "rename_list", Title = "Rename a list", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Changes the name of a list and returns the list. If sameNameListIds is returned, other lists have the same name; tell the user.")]
    public async Task<ListWriteResult> RenameListAsync(
        [Description("ID of the list from list_lists.")] string listId,
        [Description("New name.")] string name,
        CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        var id = ParseId(listId, Messages.ListNotFound);
        RequireText(name);
        await context.EnsureReadyAsync(ct).ConfigureAwait(false);

        var list = await RunAsync(() => tasks.RenameListAsync(id, name, CancellationToken.None), Messages.ListNotFound).ConfigureAwait(false);
        var open = await context.CountOpenTasksAsync(CancellationToken.None).ConfigureAwait(false);
        var sameName = await GetSameNameListIdsAsync(list).ConfigureAwait(false);
        LogCompleted(logger, "rename_list", ToolContext.ElapsedMs(started));
        return new(new(list.Id, list.Name, list.Emoji, list.IsDefault, open.GetValueOrDefault(list.Id)), sameName);
    }

    /// <summary>名前が同じ、ほかのリスト。無ければ null（結果に出さない）。</summary>
    private async Task<IReadOnlyList<Guid>?> GetSameNameListIdsAsync(TaskList list)
    {
        var same = (await lists.GetAllAsync(CancellationToken.None).ConfigureAwait(false))
            .Where(l => l.Id != list.Id && IsSameName(l.Name, list.Name))
            .Select(l => l.Id).ToList();
        return same.Count == 0 ? null : same;
    }

    /// <summary>
    /// 入れる先と同じ名前のリストがほかにあり、利用者が選んだものでなければ断る。
    /// AI は前に読んだ一覧を使い回すことがあり、そのあとで足された同じ名前のリストに気付けないため、書く直前に確かめる。
    /// </summary>
    /// <param name="listId">入れる先のリスト。null（リストの指定が無い）なら確かめない。</param>
    private async Task CheckListNameIsUniqueAsync(Guid? listId, bool confirmed, CancellationToken ct)
    {
        if (confirmed || listId is not { } id || await lists.GetAsync(id, ct).ConfigureAwait(false) is not { } list)
        {
            return;
        }

        if (await GetSameNameListIdsAsync(list).ConfigureAwait(false) is { } same)
        {
            throw new McpException(Messages.SameNameLists(list.Name, same.Count + 1));
        }
    }

    /// <summary>利用者から見て同じ名前か。前後の空白と、大文字と小文字の違いは区別しない。</summary>
    private static bool IsSameName(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>書く処理を行い、想定しているエラーを、利用者に見せる文にする。</summary>
    private static async Task<T> RunAsync<T>(Func<Task<T>> action, string notFound)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (KeyNotFoundException)
        {
            throw new McpException(notFound);
        }
        catch (DataLockTimeoutException)
        {
            throw new McpException(Messages.Busy);
        }
    }

    private static void RequireText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new McpException(Messages.EmptyText);
        }

        ToolContext.CheckLength(text, ToolContext.MaximumTextLength);
    }

    private static void CheckNote(string? note) => ToolContext.CheckLength(note, MaximumNoteLength);

    private static void CheckStepCount(int count)
    {
        if (count > MaximumStepCount)
        {
            throw new McpException(Messages.TooManySteps(MaximumStepCount));
        }
    }

    private static Guid ParseId(string id, string notFound) =>
        Guid.TryParse(id, out var parsed) ? parsed : throw new McpException(notFound);

    private static TaskClearFields ToFlag(ClearableField field) => field switch
    {
        ClearableField.Note => TaskClearFields.Note,
        ClearableField.DueDate => TaskClearFields.DueDate,
        ClearableField.ReminderAt => TaskClearFields.Reminder,
        ClearableField.Recurrence => TaskClearFields.Recurrence,
        _ => throw new McpException(Messages.InvalidArguments),
    };

    private static RecurrenceRule? ToRule(RecurrenceInput? input)
    {
        if (input is null)
        {
            return null;
        }

        var days = (input.DaysOfWeek ?? []).Aggregate(DaysOfWeek.None, (all, day) => all | day.ToFlag());
        if (input.Interval is < 1 or > MaximumInterval
            || (days != DaysOfWeek.None && input.Frequency != RecurrenceFrequency.Weekly))
        {
            throw new McpException(Messages.InvalidRecurrence(MaximumInterval));
        }

        return new(input.Frequency, input.Interval, days);
    }

    /// <summary>時差が無ければ、この PC の時刻とみなす。過ぎた日時は、知らせることができないので断る。</summary>
    private DateTimeOffset? ParseReminder(string? text)
    {
        if (text is null)
        {
            return null;
        }

        if (!DateTimeOffset.TryParseExact(
            text, DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var at))
        {
            throw new McpException(Messages.InvalidReminder);
        }

        return at > clock.UtcNow ? at : throw new McpException(Messages.ReminderInPast);
    }

    private async Task<TaskWriteResult> ToResultAsync(
        string tool, Guid taskId, long started, TaskSummary? next = null, bool? recurrenceRemoved = null)
    {
        var detail = await context.GetDetailAsync(taskId, CancellationToken.None).ConfigureAwait(false);
        LogCompleted(logger, tool, ToolContext.ElapsedMs(started));
        return new(detail, next, recurrenceRemoved);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Tool}: 書きました、{ElapsedMs} ミリ秒")]
    private static partial void LogCompleted(ILogger logger, string tool, long elapsedMs);
}
