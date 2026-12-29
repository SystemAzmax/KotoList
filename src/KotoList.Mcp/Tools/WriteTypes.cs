using System.ComponentModel;
using KotoList.Core.Models;

namespace KotoList.Mcp.Tools;

// 書くツールの引数と、返すもの。JSON の名前は camelCase になり、null の項目は出さない。

/// <summary>値を消せる項目（<c>update_task</c> の <c>clear</c>）。</summary>
public enum ClearableField
{
    Note,
    DueDate,
    ReminderAt,
    Recurrence,
}

/// <summary>繰り返しの指定。</summary>
public sealed record RecurrenceInput(
    [property: Description("Unit of the repeat.")] RecurrenceFrequency Frequency,
    [property: Description("Repeat every this many units (1-999). 2 with weekly means every other week.")] int Interval = 1,
    [property: Description("Only for weekly. Omit to repeat on the same day of the week as the due date.")] IReadOnlyList<DayOfWeek>? DaysOfWeek = null);

/// <summary>書いたあとのタスク。</summary>
/// <param name="NextOccurrence">繰り返しのタスクを完了して、作られた次の回。</param>
/// <param name="RecurrenceRemoved">期限を消したので、繰り返しも外れたとき true。</param>
/// <param name="SameTitleTaskIds">
/// タスクを作ったリストに前からある、同じ題名の未完了のタスク。わざと同じ題名にすることもあるので、断らずに伝える。
/// </param>
public sealed record TaskWriteResult(
    TaskDetail Task,
    TaskSummary? NextOccurrence = null,
    bool? RecurrenceRemoved = null,
    IReadOnlyList<Guid>? SameTitleTaskIds = null);

/// <summary>書いたあとのリスト。</summary>
/// <param name="SameNameListIds">同じ名前の、ほかのリスト。</param>
public sealed record ListWriteResult(ListInfo List, IReadOnlyList<Guid>? SameNameListIds = null);
