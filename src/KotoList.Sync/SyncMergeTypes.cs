using KotoList.Core.Models;

namespace KotoList.Sync;

/// <summary>
/// 同期フォルダーから読んだリストとタスク（同期の形式 3.1 の 1）。
/// </summary>
public sealed class SyncRemoteData
{
    /// <summary>
    /// 読めたファイルと、読めなかったファイルの ID で作る。
    /// 同じ ID が読めたものにもあれば、読めなかった ID からは外す。
    /// </summary>
    /// <param name="lists">読めたリスト（ID ごとに 1 つ。同じ ID があれば先のもの）。</param>
    /// <param name="unreadableListIds">読めなかったリストのファイルの ID。</param>
    /// <param name="tasks">読めたタスク（ID ごとに 1 つ。同じ ID があれば先のもの）。</param>
    /// <param name="unreadableTaskIds">読めなかったタスクのファイルの ID。</param>
    public SyncRemoteData(
        IEnumerable<TaskList>? lists = null,
        IEnumerable<Guid>? unreadableListIds = null,
        IEnumerable<SyncTaskRecord>? tasks = null,
        IEnumerable<Guid>? unreadableTaskIds = null)
    {
        foreach (var list in lists ?? [])
        {
            Lists.TryAdd(list.Id, list);
        }

        foreach (var record in tasks ?? [])
        {
            Tasks.TryAdd(record.Task.Id, record);
        }

        UnreadableListIds = [.. unreadableListIds ?? []];
        UnreadableListIds.ExceptWith(Lists.Keys);
        UnreadableTaskIds = [.. unreadableTaskIds ?? []];
        UnreadableTaskIds.ExceptWith(Tasks.Keys);
    }

    /// <summary>読めたリスト（削除の記録を含む）。</summary>
    public Dictionary<Guid, TaskList> Lists { get; } = [];

    /// <summary>読めたタスク（削除の記録を含む）。</summary>
    public Dictionary<Guid, SyncTaskRecord> Tasks { get; } = [];

    /// <summary>
    /// 決まった名前だが読めなかったリストのファイルの ID（壊れている、同期中で開けない、新しい版など）。
    /// 今回は取り込みも書き出しもしない。そのリストのタスクも同じ（同期の形式 3.5）。
    /// </summary>
    public HashSet<Guid> UnreadableListIds { get; }

    /// <summary>決まった名前だが読めなかったタスクのファイルの ID。今回は取り込みも書き出しもしない。</summary>
    public HashSet<Guid> UnreadableTaskIds { get; }

    /// <summary>読めなかったファイルの数。</summary>
    public int UnreadableCount => UnreadableListIds.Count + UnreadableTaskIds.Count;

    /// <summary>同期フォルダーにあるリストの ID（読めたものと読めなかったもの）。</summary>
    public HashSet<Guid> AllListIds => [.. Lists.Keys, .. UnreadableListIds];

    /// <summary>同期フォルダーにあるタスクの ID（読めたものと読めなかったもの）。</summary>
    public HashSet<Guid> AllTaskIds => [.. Tasks.Keys, .. UnreadableTaskIds];
}

/// <summary>前の同期で覚えた ID（同期の形式 2.6）。</summary>
public sealed class SyncBookkeeping
{
    /// <summary>最後に同期したときに、同期フォルダーにあったリストの ID（削除の記録と、読めなかったファイルも含む）。</summary>
    public HashSet<Guid> SeenListIds { get; init; } = [];

    /// <summary>最後に同期したときに、同期フォルダーにあったタスクの ID（削除の記録と、読めなかったファイルも含む）。</summary>
    public HashSet<Guid> SeenTaskIds { get; init; } = [];

    /// <summary>「消された可能性がある」として、利用者がまだ選んでいないリストの ID（同期の形式 3.9）。</summary>
    public HashSet<Guid> PendingListIds { get; init; } = [];

    /// <summary>「消された可能性がある」として、利用者がまだ選んでいないタスクの ID（同期の形式 3.9）。</summary>
    public HashSet<Guid> PendingTaskIds { get; init; } = [];

    /// <summary>何も覚えていないか（はじめての同期）。</summary>
    public bool IsEmpty =>
        SeenListIds.Count == 0 && SeenTaskIds.Count == 0 && PendingListIds.Count == 0 && PendingTaskIds.Count == 0;
}

/// <summary>
/// 合わせた結果。端末の中（データベース）と同期フォルダーに行うこと。
/// 端末の中は <see cref="ListsToApply"/> と <see cref="TasksToApply"/> を保存してから（<c>ISyncRepository.ApplyAsync</c>）、
/// <see cref="ListsToPurge"/> と <see cref="TasksToPurge"/> を消す（<c>ISyncRepository.PurgeAsync</c>）。
/// </summary>
public sealed class SyncMergeResult
{
    /// <summary>端末の中に、値のまま保存するリスト（ID の順）。</summary>
    public required IReadOnlyList<TaskList> ListsToApply { get; init; }

    /// <summary>端末の中に、値のまま保存するタスク（ID の順）。</summary>
    public required IReadOnlyList<SyncTaskRecord> TasksToApply { get; init; }

    /// <summary>保存したあとで、端末の中から消すリストの削除の記録（ID の順）。</summary>
    public required IReadOnlyList<Guid> ListsToPurge { get; init; }

    /// <summary>保存したあとで、端末の中から消すタスクの削除の記録（ID の順）。</summary>
    public required IReadOnlyList<Guid> TasksToPurge { get; init; }

    /// <summary>同期フォルダーに書くリスト（ID の順。<c>UpdatedBy</c> が null ならこの端末の ID を書く）。</summary>
    public required IReadOnlyList<TaskList> ListWrites { get; init; }

    /// <summary>同期フォルダーに書くタスク（ID の順）。</summary>
    public required IReadOnlyList<SyncTaskRecord> TaskWrites { get; init; }

    /// <summary>同期フォルダーから消すリストのファイルの ID（90 日たった削除の記録。ID の順）。</summary>
    public required IReadOnlyList<Guid> ListRemovals { get; init; }

    /// <summary>同期フォルダーから消すタスクのファイルの ID（90 日たった削除の記録。ID の順）。</summary>
    public required IReadOnlyList<Guid> TaskRemovals { get; init; }

    /// <summary>次の同期で使う ID。</summary>
    public required SyncBookkeeping Bookkeeping { get; init; }

    /// <summary>「消された可能性がある」もののまとめ。無ければ null。</summary>
    public SyncPendingSummary? Pending { get; init; }

    /// <summary>端末の中のリスト・タスクが変わるか（削除の記録を消すだけのときは false）。</summary>
    public bool ChangesLocalData => ListsToApply.Count > 0 || TasksToApply.Count > 0;
}
