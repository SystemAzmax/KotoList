using KotoList.Core.Models;

namespace KotoList.Mcp.Tools;

// 読むツールが返すもの。JSON の名前は camelCase になり、null の項目は出さない。

/// <summary>リスト（<c>list_lists</c>）。</summary>
/// <param name="OpenTaskCount">未完了のタスクの件数。</param>
public sealed record ListInfo(Guid Id, string Name, string? Emoji, bool IsDefault, int OpenTaskCount);

/// <summary>リストの一覧。</summary>
public sealed record ListsResult(IReadOnlyList<ListInfo> Lists);

/// <summary>一覧に出すタスク。</summary>
public sealed record TaskSummary(
    Guid Id, Guid ListId, string Title, DateOnly? DueDate, bool Important, bool MyDay, bool Completed)
{
    public static TaskSummary From(TaskItem item, DateOnly today) => new(
        item.Id, item.ListId, item.Title, item.DueDate, item.IsImportant, item.MyDayDate == today, item.IsCompleted);
}

/// <summary>タスクの一覧（<c>list_tasks</c>、<c>search_tasks</c>）。</summary>
/// <param name="Total">条件に合うタスクの件数。</param>
/// <param name="Remaining"><c>limit</c> を超えたために返していない件数。</param>
public sealed record TasksResult(IReadOnlyList<TaskSummary> Tasks, int Total, int Remaining);

/// <summary>ステップ。</summary>
public sealed record StepInfo(Guid Id, string Title, bool Completed);

/// <summary>繰り返し。</summary>
/// <param name="DaysOfWeek">週単位で、曜日を指定しているときだけ。</param>
public sealed record RecurrenceInfo(RecurrenceFrequency Frequency, int Interval, IReadOnlyList<DayOfWeek>? DaysOfWeek)
{
    public static RecurrenceInfo From(RecurrenceRule rule)
    {
        var days = Enum.GetValues<DayOfWeek>().Where(d => rule.DaysOfWeek.Contains(d)).ToList();
        return new(rule.Frequency, Math.Max(1, rule.Interval), days.Count == 0 ? null : days);
    }
}

/// <summary>1 件のタスクのすべて（<c>get_task</c>）。日時は、この PC の時差を付けて返す。</summary>
public sealed record TaskDetail(
    Guid Id,
    Guid ListId,
    string? ListName,
    string Title,
    string? Note,
    DateOnly? DueDate,
    DateTimeOffset? ReminderAt,
    RecurrenceInfo? Recurrence,
    bool Important,
    bool MyDay,
    bool Completed,
    DateTimeOffset? CompletedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<StepInfo> Steps);
