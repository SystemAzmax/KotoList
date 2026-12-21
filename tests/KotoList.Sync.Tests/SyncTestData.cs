using KotoList.Core.Models;

namespace KotoList.Sync.Tests;

/// <summary>合わせ方のテストで使う、リストとタスクを作る道具。</summary>
internal static class SyncTestData
{
    /// <summary>この端末の ID。</summary>
    public static readonly Guid Me = Guid.Parse("55555555-5555-4555-8555-555555555555");

    /// <summary>ほかの端末の ID（<see cref="Me"/> より小さい）。</summary>
    public static readonly Guid Other = Guid.Parse("11111111-1111-4111-8111-111111111111");

    /// <summary>ほかの端末の ID（<see cref="Me"/> より大きい）。</summary>
    public static readonly Guid Bigger = Guid.Parse("99999999-9999-4999-8999-999999999999");

    public static readonly DateTimeOffset T1 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset T2 = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset T3 = new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset Now = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);

    /// <summary>決まった ID（数字が大きいほど、文字列の順でも後ろ）。</summary>
    public static Guid Id(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:D12}");

    public static TaskList List(
        Guid id,
        DateTimeOffset updated,
        Guid? by = null,
        bool deleted = false,
        bool isDefault = false,
        string name = "リスト",
        DateTimeOffset? created = null,
        string sortKey = "n") => new()
        {
            Id = id,
            Name = name,
            SortKey = sortKey,
            IsDefault = isDefault,
            CreatedAt = created ?? T1,
            UpdatedAt = updated,
            UpdatedBy = by,
            IsDeleted = deleted,
            DeletedAt = deleted ? updated : null,
        };

    public static SyncTaskRecord Item(
        Guid id,
        Guid listId,
        DateTimeOffset updated,
        Guid? by = null,
        bool deleted = false,
        string title = "タスク",
        DateTimeOffset? reminderAt = null,
        params TaskStep[] steps) => new(
            new TaskItem
            {
                Id = id,
                ListId = listId,
                Title = title,
                SortKey = "n",
                ReminderAt = reminderAt,
                CreatedAt = T1,
                UpdatedAt = updated,
                UpdatedBy = by,
                IsDeleted = deleted,
                DeletedAt = deleted ? updated : null,
            },
            deleted ? [] : steps);

    public static SyncSnapshot Local(IEnumerable<TaskList>? lists = null, IEnumerable<SyncTaskRecord>? tasks = null) =>
        new([.. lists ?? []], [.. tasks ?? []]);

    public static SyncRemoteData Remote(
        IEnumerable<TaskList>? lists = null,
        IEnumerable<SyncTaskRecord>? tasks = null,
        IEnumerable<Guid>? unreadableLists = null,
        IEnumerable<Guid>? unreadableTasks = null) => new(lists, unreadableLists, tasks, unreadableTasks);

    public static SyncBookkeeping Seen(IEnumerable<Guid>? lists = null, IEnumerable<Guid>? tasks = null) => new()
    {
        SeenListIds = [.. lists ?? []],
        SeenTaskIds = [.. tasks ?? []],
    };

    public static SyncMergeResult Merge(
        SyncSnapshot local,
        SyncRemoteData remote,
        SyncBookkeeping? bookkeeping = null,
        SyncStartMode? startMode = null,
        SyncPendingDecision? decision = null) =>
        SyncMerge.Merge(local, remote, bookkeeping ?? new SyncBookkeeping(), Me, Now, startMode, decision);

    public static IEnumerable<Guid> Ids(this IEnumerable<TaskList> lists) => lists.Select(l => l.Id);

    public static IEnumerable<Guid> Ids(this IEnumerable<SyncTaskRecord> tasks) => tasks.Select(r => r.Task.Id);
}
