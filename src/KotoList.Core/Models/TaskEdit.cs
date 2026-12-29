namespace KotoList.Core.Models;

/// <summary>値を消せる項目。</summary>
[Flags]
public enum TaskClearFields
{
    None = 0,
    Note = 1 << 0,
    DueDate = 1 << 1,
    Reminder = 1 << 2,
    Recurrence = 1 << 3,
}

/// <summary>新しく作るタスクの内容（<see cref="Services.TaskService.CreateTaskAsync"/>）。</summary>
public sealed record TaskDraft(string Title)
{
    /// <summary>入れるリスト。null なら既定のリスト。</summary>
    public Guid? ListId { get; init; }

    public string? Note { get; init; }

    public DateOnly? DueDate { get; init; }

    public DateTimeOffset? ReminderAt { get; init; }

    public bool IsImportant { get; init; }

    public bool AddToMyDay { get; init; }

    public RecurrenceRule? Recurrence { get; init; }

    /// <summary>ステップのタイトル。この順に並べる。</summary>
    public IReadOnlyList<string> Steps { get; init; } = [];
}

/// <summary>
/// タスクの、まとめて変える項目（<see cref="Services.TaskService.EditTaskAsync"/>）。null の項目は変えない。
/// 値を消すときは <see cref="Clear"/> に入れる。
/// </summary>
public sealed record TaskEdit
{
    public string? Title { get; init; }

    /// <summary>移動先のリスト。</summary>
    public Guid? ListId { get; init; }

    public string? Note { get; init; }

    public DateOnly? DueDate { get; init; }

    public DateTimeOffset? ReminderAt { get; init; }

    public bool? IsImportant { get; init; }

    public bool? InMyDay { get; init; }

    public RecurrenceRule? Recurrence { get; init; }

    public TaskClearFields Clear { get; init; }
}
