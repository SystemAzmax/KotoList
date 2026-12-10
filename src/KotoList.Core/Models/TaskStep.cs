namespace KotoList.Core.Models;

/// <summary>ステップ（サブタスク）（設計書 5.2）。</summary>
public class TaskStep : SyncEntity
{
    /// <summary>親タスクの ID。</summary>
    public Guid TaskId { get; set; }

    /// <summary>タイトル。</summary>
    public string Title { get; set; } = "";

    /// <summary>完了しているか。</summary>
    public bool IsCompleted { get; set; }

    /// <summary>並び順（<see cref="Domain.SortKeyGenerator"/> で作る）。</summary>
    public string SortKey { get; set; } = "";
}
