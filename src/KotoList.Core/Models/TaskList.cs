namespace KotoList.Core.Models;

/// <summary>リスト（設計書 5.2）。</summary>
public class TaskList : SyncEntity
{
    /// <summary>リスト名。</summary>
    public string Name { get; set; } = "";

    /// <summary>アイコン代わりの絵文字。</summary>
    public string? Emoji { get; set; }

    /// <summary>テーマ色（例: <c>#0078D4</c>）。</summary>
    public string? Color { get; set; }

    /// <summary>並び順（<see cref="Domain.SortKeyGenerator"/> で作る）。</summary>
    public string SortKey { get; set; } = "";

    /// <summary>既定のリスト（「タスク」）。削除できない。</summary>
    public bool IsDefault { get; set; }

    /// <summary>取り込み元（例: <see cref="TaskSources.MicrosoftToDo"/>）。アプリで作ったリストは null。</summary>
    public string? Source { get; set; }

    /// <summary>取り込み元でのリストの ID。もう一度取り込むときに、同じリストに入れるために使う。</summary>
    public string? SourceId { get; set; }
}
