namespace KotoList.Core.Models;

/// <summary>タスク（設計書 5.2）。</summary>
public class TaskItem : SyncEntity
{
    /// <summary>所属するリストの ID。</summary>
    public Guid ListId { get; set; }

    /// <summary>タイトル。</summary>
    public string Title { get; set; } = "";

    /// <summary>メモ。</summary>
    public string? Note { get; set; }

    /// <summary>完了しているか。</summary>
    public bool IsCompleted { get; set; }

    /// <summary>完了した日時（UTC）。</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>
    /// 完了にしたが、まだ完了済みに移さず、一覧のその場に残しているか（設計書 7.2）。
    /// 「完了したタスクを片付ける」で false にする。完了していないときは常に false。同期する（同期の形式 2.3）。
    /// </summary>
    public bool StaysInPlace { get; set; }

    /// <summary>重要フラグ。</summary>
    public bool IsImportant { get; set; }

    /// <summary>期限（日付のみ）。</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>リマインダーの日時（UTC）。</summary>
    public DateTimeOffset? ReminderAt { get; set; }

    /// <summary>繰り返し。繰り返さないときは null。</summary>
    public RecurrenceRule? Recurrence { get; set; }

    /// <summary>「今日の予定」に追加した日。当日と一致する場合だけ「今日の予定」に表示する。</summary>
    public DateOnly? MyDayDate { get; set; }

    /// <summary>リスト内の並び順（<see cref="Domain.SortKeyGenerator"/> で作る）。</summary>
    public string SortKey { get; set; } = "";

    /// <summary>取り込み元（例: <see cref="TaskSources.MicrosoftToDo"/>）。アプリで作ったタスクは null。</summary>
    public string? Source { get; set; }

    /// <summary>取り込み元での ID。重複して取り込まないために使う。</summary>
    public string? SourceId { get; set; }
}
