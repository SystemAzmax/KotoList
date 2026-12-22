using KotoList.Core.Models;

namespace KotoList.Sync;

/// <summary>
/// 端末の中と同期フォルダーを合わせる（同期の形式 3 章）。ファイルもデータベースも読み書きしない純粋な関数。
/// かんたんルーレットの <c>SyncMerge</c> を、リストとタスクに合わせて書き直した。
/// </summary>
/// <remarks>
/// 端末の中で <see cref="SyncEntity.UpdatedBy"/> が null のものは「この端末で変えた」もの（同期の形式 3.12）。
/// この端末で変えたことにするときは、更新日時を <c>now</c> にし、<see cref="SyncEntity.UpdatedBy"/> を null にする
/// （ファイルに書くときに、この端末の ID が入る）。
/// </remarks>
public static class SyncMerge
{
    /// <summary>
    /// 端末の中と同期フォルダーを合わせる。
    /// </summary>
    /// <param name="local">端末の中のすべてのリストとタスク（削除の記録を含む）。</param>
    /// <param name="remote">同期フォルダーから読んだもの。</param>
    /// <param name="bookkeeping">前の同期で覚えた ID。</param>
    /// <param name="deviceId">この端末の ID。</param>
    /// <param name="now">今の日時（90 日の判定と、この端末で変えたものの更新日時に使う）。</param>
    /// <param name="startMode">
    /// はじめての同期の合わせ方（同期の形式 3.8）。null ならふだんの同期。指定したときは、覚えた ID を使わない。
    /// </param>
    /// <param name="pendingDecision">
    /// 「消された可能性がある」ものについて利用者が選んだこと（同期の形式 3.9）。
    /// <paramref name="bookkeeping"/> の保留中の ID のうち、今回も同期フォルダーに無いものにだけ使う。
    /// </param>
    public static SyncMergeResult Merge(
        SyncSnapshot local,
        SyncRemoteData remote,
        SyncBookkeeping bookkeeping,
        Guid deviceId,
        DateTimeOffset now,
        SyncStartMode? startMode = null,
        SyncPendingDecision? pendingDecision = null)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(remote);
        ArgumentNullException.ThrowIfNull(bookkeeping);

        var lists = new Store<TaskList>(local.Lists, remote.Lists, remote.UnreadableListIds, ListOps, deviceId, now);
        var tasks = new Store<SyncTaskRecord>(local.Tasks, remote.Tasks, remote.UnreadableTaskIds, TaskOps, deviceId, now);

        // 読めなかったリストのファイルのタスクは、今回は取り込みも書き出しもしない（3.5）
        bool InUnreadableList(Guid taskId) =>
            (tasks.Original.TryGetValue(taskId, out var l) && remote.UnreadableListIds.Contains(l.Task.ListId))
            || (remote.Tasks.TryGetValue(taskId, out var r) && remote.UnreadableListIds.Contains(r.Task.ListId));

        // 3.2：リストを先に合わせ、そのあとタスクを合わせる
        switch (startMode)
        {
            case null:
                lists.MergeAll(bookkeeping.SeenListIds, bookkeeping.PendingListIds, pendingDecision, _ => false);
                tasks.MergeAll(bookkeeping.SeenTaskIds, bookkeeping.PendingTaskIds, pendingDecision, InUnreadableList);
                break;

            case SyncStartMode.Merge:
                // 同期先を変えたときと同じく、覚えた ID は使わない（2.6）
                lists.MergeAll(new HashSet<Guid>(), new HashSet<Guid>(), null, _ => false);
                tasks.MergeAll(new HashSet<Guid>(), new HashSet<Guid>(), null, InUnreadableList);
                break;

            case SyncStartMode.UseRemote:
                // 同期フォルダーに既定のリストが無いときは、この端末の既定のリストを残す
                var keptDefault = remote.Lists.Values.Any(l => !l.IsDeleted && l.IsDefault)
                    ? null
                    : OrderDefaults(lists.Original.Values.Where(l => !l.IsDeleted && l.IsDefault)).FirstOrDefault()?.Id;
                lists.UseRemote(id => id == keptDefault, _ => false);
                tasks.UseRemote(_ => false, InUnreadableList);
                break;

            case SyncStartMode.UseLocal:
                lists.UseLocal(_ => false);
                tasks.UseLocal(InUnreadableList);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(startMode), startMode, null);
        }

        MergeDefaultLists(lists, tasks, remote, now);
        MoveOrphanTasks(lists, tasks, remote, now);
        KeepTombstonesInKnownLists(lists, tasks);

        return new SyncMergeResult
        {
            ListsToApply = lists.SortedApplies(),
            TasksToApply = tasks.SortedApplies(),
            ListsToPurge = Sorted(lists.Purges),
            TasksToPurge = Sorted(tasks.Purges),
            ListWrites = lists.SortedWrites(),
            TaskWrites = tasks.SortedWrites(),
            ListRemovals = Sorted(lists.Removals),
            TaskRemovals = Sorted(tasks.Removals),
            Bookkeeping = new SyncBookkeeping
            {
                SeenListIds = remote.AllListIds,
                SeenTaskIds = remote.AllTaskIds,
                PendingListIds = lists.Pending,
                PendingTaskIds = tasks.Pending,
            },
            Pending = Summarize(lists, tasks),
        };
    }

    /// <summary>
    /// 同期フォルダーのほうを採るかを決める（同期の形式 3.1 の 2）。
    /// 比べるときの更新日時の新しいほう → 同じなら削除の記録 → それも同じなら最後に変えた端末の ID を
    /// 小文字の文字列で比べて大きいほう → それも同じなら同期フォルダーのほう。
    /// </summary>
    /// <param name="local">端末の中のもの（<see cref="SyncEntity.UpdatedBy"/> が null ならこの端末）。</param>
    /// <param name="remote">同期フォルダーのもの（<see cref="SyncEntity.UpdatedBy"/> が null なら空の文字列。2.8）。</param>
    /// <param name="deviceId">この端末の ID。</param>
    public static bool PrefersRemote(SyncEntity local, SyncEntity remote, Guid deviceId)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(remote);
        var order = Compare(remote, RemoteByText(remote), local, SyncFormat.IdText(local.UpdatedBy ?? deviceId));
        return order >= 0;
    }

    /// <summary>
    /// 同期フォルダーの 2 つのファイルのうち、<paramref name="x"/> のほうが新しいか（3.1 の 2 の決まり。同じなら false）。
    /// 大文字・小文字だけが違う名前のファイルが 2 つあったときに使う。
    /// </summary>
    public static bool IsNewer(SyncEntity x, SyncEntity y)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Compare(x, RemoteByText(x), y, RemoteByText(y)) > 0;
    }

    /// <summary>削除の記録が 90 日たったかを調べる（削除した日時 + 90 日 ≦ 今。同期の形式 2.4）。</summary>
    public static bool IsExpired(SyncEntity entity, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return entity.IsDeleted
            && SyncFormat.ComparableUpdatedAt(entity) + SyncFormat.TombstoneRetention <= SyncTimestamp.Truncate(now);
    }

    /// <summary>
    /// 利用者のデータがあるか（同期の形式 3.8）。削除の記録は数えない。
    /// はじめて入れた PC には既定のリストしか無いので、タスクが無く、既定のリストだけのときは「無い」とする。
    /// </summary>
    public static bool HasUserData(IEnumerable<TaskList> lists, IEnumerable<SyncTaskRecord> tasks)
    {
        ArgumentNullException.ThrowIfNull(lists);
        ArgumentNullException.ThrowIfNull(tasks);
        return tasks.Any(r => !r.Task.IsDeleted) || lists.Any(l => !l.IsDeleted && !l.IsDefault);
    }

    // ---- 3.4、3.5 ----

    /// <summary>
    /// 既定のリストが 2 つ以上あれば、作成日時の古いもの（同じなら ID の小さいもの）に 1 つにまとめる（同期の形式 3.4）。
    /// 既定でなくなったリストのタスクは既定のリストに移し、そのリストは削除の記録にする。
    /// </summary>
    private static void MergeDefaultLists(Store<TaskList> lists, Store<SyncTaskRecord> tasks, SyncRemoteData remote, DateTimeOffset now)
    {
        var defaults = OrderDefaults(lists.Local.Values.Where(l =>
            !l.IsDeleted && l.IsDefault && !remote.UnreadableListIds.Contains(l.Id) && !lists.Pending.Contains(l.Id))).ToList();
        if (defaults.Count < 2)
        {
            return;
        }

        var kept = defaults[0];
        foreach (var merged in defaults.Skip(1))
        {
            // 「消された可能性がある」タスクと、ファイルが読めなかったタスクは移さない（読めなかったファイルを上書きしないため）
            foreach (var record in tasks.LiveRecordsIn(merged.Id).Where(r =>
                         !tasks.Pending.Contains(r.Task.Id) && !remote.UnreadableTaskIds.Contains(r.Task.Id)))
            {
                tasks.Changed(MovedTo(record, kept.Id, now));
            }

            lists.Changed(lists.Tombstone(merged));
        }
    }

    /// <summary>
    /// 削除の記録になっている（または存在しない）リストを指すタスクを、既定のリストに移す（同期の形式 3.5）。
    /// リストのファイルが読めなかっただけのとき、タスクのファイルが読めなかったとき（上書きしないため）、
    /// 「消された可能性がある」タスクは移さない。
    /// </summary>
    private static void MoveOrphanTasks(Store<TaskList> lists, Store<SyncTaskRecord> tasks, SyncRemoteData remote, DateTimeOffset now)
    {
        var liveListIds = lists.Local.Values.Where(l => !l.IsDeleted).Select(l => l.Id).ToHashSet();
        var defaultListId = OrderDefaults(lists.Local.Values.Where(l =>
            !l.IsDeleted && l.IsDefault && !lists.Pending.Contains(l.Id))).FirstOrDefault()?.Id;

        foreach (var record in tasks.Local.Values.OrderBy(r => r.Task.Id, IdComparer).ToList())
        {
            var task = record.Task;
            if (task.IsDeleted
                || liveListIds.Contains(task.ListId)
                || remote.UnreadableListIds.Contains(task.ListId)
                || remote.UnreadableTaskIds.Contains(task.Id)
                || tasks.Pending.Contains(task.Id))
            {
                continue;
            }

            if (defaultListId is { } target)
            {
                tasks.Changed(MovedTo(record, target, now));
            }
            else
            {
                // 移す先が無い（ふつうは起きない）。行き先の無いリストを指すと保存できないので、今回は取り込まない
                tasks.Applies.Remove(task.Id);
            }
        }
    }

    /// <summary>
    /// 端末の中に保存するタスクが、端末の中にあるリストを指すようにする（無いリストを指すと保存できないため）。
    /// 削除の記録は、端末の中の前のリストのままにする（削除の記録のリストは比べるときに使わない）。
    /// </summary>
    private static void KeepTombstonesInKnownLists(Store<TaskList> lists, Store<SyncTaskRecord> tasks)
    {
        var known = lists.Original.Keys.Concat(lists.Applies.Keys).ToHashSet();
        foreach (var (id, record) in tasks.Applies.ToList())
        {
            if (known.Contains(record.Task.ListId))
            {
                continue;
            }

            if (record.Task.IsDeleted
                && tasks.Original.TryGetValue(id, out var original)
                && known.Contains(original.Task.ListId))
            {
                var copy = CopyTask(record);
                copy.Task.ListId = original.Task.ListId;
                tasks.Applies[id] = copy;
                if (tasks.Local.ContainsKey(id))
                {
                    tasks.Local[id] = copy;
                }
            }
            else
            {
                tasks.Applies.Remove(id);
            }
        }
    }

    /// <summary>「消された可能性がある」ものを、リストごとにまとめる（同期の形式 3.9）。</summary>
    private static SyncPendingSummary? Summarize(Store<TaskList> lists, Store<SyncTaskRecord> tasks)
    {
        if (lists.Pending.Count == 0 && tasks.Pending.Count == 0)
        {
            return null;
        }

        var taskCounts = tasks.Pending
            .Select(id => tasks.Local[id].Task.ListId)
            .GroupBy(listId => listId)
            .ToDictionary(g => g.Key, g => g.Count());
        var groups = lists.Pending.Concat(taskCounts.Keys).Distinct()
            .Select(id => (Id: id, List: lists.Local.GetValueOrDefault(id) ?? lists.Original.GetValueOrDefault(id)))
            .OrderBy(g => g.List?.SortKey ?? "", StringComparer.Ordinal)
            .ThenBy(g => g.Id, IdComparer)
            .Select(g => new SyncPendingGroup(
                g.List?.Name ?? "",
                lists.Pending.Contains(g.Id),
                taskCounts.GetValueOrDefault(g.Id)))
            .ToList();
        return new SyncPendingSummary(lists.Pending.Count, tasks.Pending.Count, groups);
    }

    // ---- 内部 ----

    private static readonly Comparer<Guid> IdComparer = Comparer<Guid>.Create(SyncFormat.CompareIds);

    private static readonly EntityOps<TaskList> ListOps = new(
        l => l,
        SyncFormat.EncodeList,
        CopyList,
        CopyList);

    private static readonly EntityOps<SyncTaskRecord> TaskOps = new(
        r => r.Task,
        SyncFormat.EncodeTask,
        CopyTask,
        r => new SyncTaskRecord(CopyTask(r).Task, []));

    /// <summary>既定のリストを、残すほうから順に並べる（作成日時の古い順、同じなら ID の順）。</summary>
    private static IEnumerable<TaskList> OrderDefaults(IEnumerable<TaskList> defaults) =>
        defaults
            .OrderBy(l => SyncTimestamp.Truncate(l.CreatedAt))
            .ThenBy(l => l.Id, IdComparer);

    /// <summary>タスクを別のリストに移したもの（この端末で今変えたことにする）。</summary>
    private static SyncTaskRecord MovedTo(SyncTaskRecord record, Guid listId, DateTimeOffset now)
    {
        var copy = CopyTask(record);
        copy.Task.ListId = listId;
        copy.Task.UpdatedAt = now;
        copy.Task.UpdatedBy = null;
        return copy;
    }

    /// <summary>比べる（x が新しければ正）。</summary>
    private static int Compare(SyncEntity x, string xBy, SyncEntity y, string yBy)
    {
        var order = SyncFormat.ComparableUpdatedAt(x).CompareTo(SyncFormat.ComparableUpdatedAt(y));
        if (order != 0)
        {
            return order;
        }

        if (x.IsDeleted != y.IsDeleted)
        {
            return x.IsDeleted ? 1 : -1;
        }

        return string.CompareOrdinal(xBy, yBy);
    }

    /// <summary>同期フォルダーのものの、比べるための最後に変えた端末（無ければ空の文字列。2.8）。</summary>
    private static string RemoteByText(SyncEntity entity) =>
        entity.UpdatedBy is { } id ? SyncFormat.IdText(id) : "";

    private static List<Guid> Sorted(IEnumerable<Guid> ids) => [.. ids.Order(IdComparer)];

    private static TaskList CopyList(TaskList l) => new()
    {
        Id = l.Id,
        Name = l.Name,
        Emoji = l.Emoji,
        Color = l.Color,
        SortKey = l.SortKey,
        IsDefault = l.IsDefault,
        Source = l.Source,
        SourceId = l.SourceId,
        CreatedAt = l.CreatedAt,
        UpdatedAt = l.UpdatedAt,
        UpdatedBy = l.UpdatedBy,
        IsDeleted = l.IsDeleted,
        DeletedAt = l.DeletedAt,
    };

    private static SyncTaskRecord CopyTask(SyncTaskRecord r)
    {
        var t = r.Task;
        return new SyncTaskRecord(
            new TaskItem
            {
                Id = t.Id,
                ListId = t.ListId,
                Title = t.Title,
                Note = t.Note,
                IsCompleted = t.IsCompleted,
                CompletedAt = t.CompletedAt,
                StaysInPlace = t.StaysInPlace,
                IsImportant = t.IsImportant,
                DueDate = t.DueDate,
                ReminderAt = t.ReminderAt,
                Recurrence = t.Recurrence,
                MyDayDate = t.MyDayDate,
                SortKey = t.SortKey,
                Source = t.Source,
                SourceId = t.SourceId,
                CreatedAt = t.CreatedAt,
                UpdatedAt = t.UpdatedAt,
                UpdatedBy = t.UpdatedBy,
                IsDeleted = t.IsDeleted,
                DeletedAt = t.DeletedAt,
            },
            r.Steps);
    }

    /// <summary>リストとタスクで違う処理。</summary>
    /// <param name="EntityOf">比べるときに使う、更新日時などを持つもの。</param>
    /// <param name="Encode">ファイルの中身にする（中身が同じかを比べるため）。</param>
    /// <param name="Copy">写しを作る（入力を書き換えないため）。</param>
    /// <param name="CopyForTombstone">削除の記録にするための写しを作る（タスクはステップを除く）。</param>
    private sealed record EntityOps<T>(
        Func<T, SyncEntity> EntityOf,
        Func<T, Guid, byte[]> Encode,
        Func<T, T> Copy,
        Func<T, T> CopyForTombstone);

    /// <summary>リストかタスクの、合わせている途中の状態。</summary>
    private sealed class Store<T>
        where T : class
    {
        private readonly Dictionary<Guid, T> remote;
        private readonly HashSet<Guid> unreadable;
        private readonly EntityOps<T> ops;
        private readonly Guid deviceId;
        private readonly DateTimeOffset now;

        public Store(
            IEnumerable<T> local,
            Dictionary<Guid, T> remote,
            HashSet<Guid> unreadable,
            EntityOps<T> ops,
            Guid deviceId,
            DateTimeOffset now)
        {
            this.remote = remote;
            this.unreadable = unreadable;
            this.ops = ops;
            this.deviceId = deviceId;
            this.now = now;
            foreach (var item in local)
            {
                Original.TryAdd(ops.EntityOf(item).Id, item);
            }

            foreach (var (id, item) in Original)
            {
                Local[id] = item;
            }
        }

        /// <summary>合わせる前の、端末の中のもの（削除の記録を含む）。</summary>
        public Dictionary<Guid, T> Original { get; } = [];

        /// <summary>合わせたあとの、端末の中のもの（削除の記録を含む）。</summary>
        public Dictionary<Guid, T> Local { get; } = [];

        /// <summary>端末の中に保存するもの。</summary>
        public Dictionary<Guid, T> Applies { get; } = [];

        /// <summary>端末の中から消す削除の記録。</summary>
        public HashSet<Guid> Purges { get; } = [];

        /// <summary>同期フォルダーに書くもの。</summary>
        public Dictionary<Guid, T> Writes { get; } = [];

        /// <summary>同期フォルダーから消すファイル。</summary>
        public HashSet<Guid> Removals { get; } = [];

        /// <summary>合わせたあとの保留中の ID。</summary>
        public HashSet<Guid> Pending { get; private set; } = [];

        /// <summary>ふだんの合わせ方（3.1、3.9）。</summary>
        public void MergeAll(
            IReadOnlySet<Guid> seen,
            IReadOnlySet<Guid> previousPending,
            SyncPendingDecision? decision,
            Func<Guid, bool> skip)
        {
            var pending = new HashSet<Guid>(previousPending);
            foreach (var id in AllIds())
            {
                // 1. 読めなかったファイルは、今回は取り込みも書き出しもしない
                if (unreadable.Contains(id) || skip(id))
                {
                    continue;
                }

                var local = Local.GetValueOrDefault(id);
                var remoteItem = remote.GetValueOrDefault(id);
                if (local is null)
                {
                    // 同期フォルダーにしかない → それを採る
                    TakeRemote(remoteItem!);
                }
                else if (remoteItem is null)
                {
                    MergeLocalOnly(local, seen, pending, decision is not null && previousPending.Contains(id) ? decision : null);
                }
                else
                {
                    // 同期フォルダーに現れた保留中の ID は、保留を外してふつうに合わせる
                    pending.Remove(id);
                    if (PrefersRemote(Entity(local), Entity(remoteItem), deviceId))
                    {
                        TakeRemote(remoteItem);
                    }
                    else
                    {
                        TakeLocal(local, remoteItem);
                    }
                }
            }

            // 保留中の ID は、端末の中にあり同期フォルダーに無いものだけ残す
            pending.RemoveWhere(id =>
                !Local.TryGetValue(id, out var item) || Entity(item).IsDeleted || remote.ContainsKey(id) || unreadable.Contains(id));
            Pending = pending;
        }

        /// <summary>「同期先のデータを使う」（3.8）。端末の中だけにあるものは消す。</summary>
        /// <param name="keep">端末の中だけにあっても残すもの（同期フォルダーに既定のリストが無いときの、既定のリスト）。</param>
        /// <param name="skip">今回は扱わないもの。</param>
        public void UseRemote(Func<Guid, bool> keep, Func<Guid, bool> skip)
        {
            foreach (var id in AllIds())
            {
                if (unreadable.Contains(id) || skip(id))
                {
                    continue;
                }

                var local = Local.GetValueOrDefault(id);
                var remoteItem = remote.GetValueOrDefault(id);
                if (remoteItem is not null && !Entity(remoteItem).IsDeleted)
                {
                    if (local is null || !Same(local, remoteItem))
                    {
                        Local[id] = remoteItem;
                        Applies[id] = remoteItem;
                    }

                    continue;
                }

                if (remoteItem is not null && IsExpired(Entity(remoteItem), now))
                {
                    Removals.Add(id);
                }

                if (local is null)
                {
                    continue;
                }

                if (Entity(local).IsDeleted)
                {
                    DropLocalTombstone(id);
                }
                else if (keep(id))
                {
                    TakeLocal(local, remoteItem);
                }
                else
                {
                    Discard(id);
                }
            }
        }

        /// <summary>
        /// 「この端末のデータを使う」（3.8）。端末の中のものを今の日時で書き、同期フォルダーにだけあるものは
        /// 今の日時の削除の記録にする（ほかの端末に残っている、もっと新しい変更に負けないように）。
        /// </summary>
        public void UseLocal(Func<Guid, bool> skip)
        {
            foreach (var id in AllIds())
            {
                if (unreadable.Contains(id) || skip(id))
                {
                    continue;
                }

                var local = Local.GetValueOrDefault(id);
                var remoteItem = remote.GetValueOrDefault(id);
                if (local is not null && !Entity(local).IsDeleted)
                {
                    Changed(Stamped(local));
                }
                else if (remoteItem is not null)
                {
                    var tombstone = Tombstone(remoteItem);
                    Writes[id] = tombstone;
                    if (local is not null)
                    {
                        // 端末の中の削除の記録も合わせる（受け取らない削除の記録は保存しない）
                        Local[id] = tombstone;
                        Applies[id] = tombstone;
                    }
                }
                else if (local is not null)
                {
                    // 同期フォルダーに無い、端末の中だけの削除の記録は、伝える相手が無いので消す
                    DropLocalTombstone(id);
                }
            }

            Pending = [];
        }

        /// <summary>端末の中のもので、今あるタスク（削除の記録でないもの）のうち、リストに入っているもの（タスクのとき）。</summary>
        public IEnumerable<SyncTaskRecord> LiveRecordsIn(Guid listId) =>
            Local.Values.OfType<SyncTaskRecord>()
                .Where(r => !r.Task.IsDeleted && r.Task.ListId == listId)
                .OrderBy(r => r.Task.Id, IdComparer)
                .ToList();

        /// <summary>この端末で変えたものとして、端末の中に保存し、同期フォルダーに書く。</summary>
        public void Changed(T item)
        {
            var id = Entity(item).Id;
            Local[id] = item;
            Applies[id] = item;
            Writes[id] = item;
        }

        /// <summary>今の日時の削除の記録にしたもの（この端末で今変えたことにする）。</summary>
        public T Tombstone(T item)
        {
            var copy = ops.CopyForTombstone(item);
            var entity = Entity(copy);
            entity.IsDeleted = true;
            entity.DeletedAt = now;
            entity.UpdatedAt = now;
            entity.UpdatedBy = null;
            return copy;
        }

        public List<T> SortedApplies() => [.. Applies.OrderBy(p => p.Key, IdComparer).Select(p => p.Value)];

        public List<T> SortedWrites() => [.. Writes.OrderBy(p => p.Key, IdComparer).Select(p => p.Value)];

        private SyncEntity Entity(T item) => ops.EntityOf(item);

        /// <summary>端末の中と同期フォルダーの、どちらかにある ID（小文字の文字列の順）。</summary>
        private List<Guid> AllIds() =>
            [.. Local.Keys.Concat(remote.Keys).Concat(unreadable).Distinct().Order(IdComparer)];

        /// <summary>端末の中にだけある ID を合わせる（3.1 の 2、3.9）。</summary>
        private void MergeLocalOnly(T local, IReadOnlySet<Guid> seen, HashSet<Guid> pending, SyncPendingDecision? decision)
        {
            var id = Entity(local).Id;
            if (Entity(local).IsDeleted)
            {
                if (seen.Contains(id) || pending.Contains(id))
                {
                    // 同期フォルダーで 90 日たって消えた（または保留中に消した）→ 端末の中からも消す
                    DropLocalTombstone(id);
                    pending.Remove(id);
                }
                else
                {
                    TakeLocal(local, null);
                }
            }
            else if (pending.Contains(id))
            {
                // 保留中：利用者が選んでいなければ、書き戻しも削除もしない（3.9 でまた聞く）
                switch (decision)
                {
                    case SyncPendingDecision.DeleteAll:
                        pending.Remove(id);
                        Discard(id);
                        break;

                    case SyncPendingDecision.RestoreAll:
                        pending.Remove(id);
                        Changed(Stamped(local));
                        break;
                }
            }
            else if (seen.Contains(id))
            {
                // ほかの端末で消されてから 90 日たった可能性がある → 利用者に選んでもらう
                pending.Add(id);
            }
            else
            {
                // この端末で作ったもの → 書く
                TakeLocal(local, null);
            }
        }

        /// <summary>同期フォルダーのほうを採り、端末の中を置き換える（中身が同じなら何もしない）。</summary>
        private void TakeRemote(T remoteItem)
        {
            var entity = Entity(remoteItem);
            var id = entity.Id;
            var local = Local.GetValueOrDefault(id);
            if (IsExpired(entity, now))
            {
                // 90 日たった削除の記録は、端末の中からも同期フォルダーからも消す
                if (local is not null)
                {
                    if (!Entity(local).IsDeleted)
                    {
                        Applies[id] = remoteItem; // 消せるよう、先に削除の記録にする
                    }

                    Purges.Add(id);
                    Local.Remove(id);
                }

                Removals.Add(id);
                return;
            }

            if (entity.IsDeleted && local is null)
            {
                // 端末の中に無いものの削除の記録は、受け取っても何も変わらないので保存しない
                return;
            }

            if (local is not null && Same(local, remoteItem))
            {
                return;
            }

            Local[id] = remoteItem;
            Applies[id] = remoteItem;
        }

        /// <summary>端末の中のほうを採り、同期フォルダーに書く（中身が同じなら書かない）。</summary>
        private void TakeLocal(T local, T? remoteItem)
        {
            var id = Entity(local).Id;
            if (IsExpired(Entity(local), now) && (remoteItem is null || Entity(remoteItem).IsDeleted))
            {
                // 90 日たった削除の記録：端末の中から消し、同期フォルダーにあれば消す
                Purges.Add(id);
                Local.Remove(id);
                if (remoteItem is not null)
                {
                    Removals.Add(id);
                }

                return;
            }

            Local[id] = local;
            if (remoteItem is not null && Same(local, remoteItem))
            {
                return;
            }

            Writes[id] = local;
        }

        /// <summary>端末の中から消す（削除の記録も残さない）。今あるものは、先に削除の記録にしてから消す。</summary>
        private void Discard(Guid id)
        {
            if (Local.TryGetValue(id, out var local) && !Entity(local).IsDeleted)
            {
                Applies[id] = Tombstone(local);
            }

            Writes.Remove(id);
            Purges.Add(id);
            Local.Remove(id);
        }

        /// <summary>端末の中の削除の記録を消す。</summary>
        private void DropLocalTombstone(Guid id)
        {
            Purges.Add(id);
            Local.Remove(id);
        }

        /// <summary>更新日時を今にし、この端末で変えたことにしたもの。</summary>
        private T Stamped(T item)
        {
            var copy = ops.Copy(item);
            var entity = Entity(copy);
            entity.UpdatedAt = now;
            entity.UpdatedBy = null;
            return copy;
        }

        /// <summary>
        /// 同じ中身か。どちらも削除の記録なら、削除した日時と最後に変えた端末だけを比べる（削除の記録の中身は使わないため）。
        /// それ以外は、ファイルに書いたときのバイト列で比べる。
        /// </summary>
        private bool Same(T x, T y)
        {
            var ex = Entity(x);
            var ey = Entity(y);
            if (ex.IsDeleted && ey.IsDeleted)
            {
                return SyncFormat.ComparableUpdatedAt(ex) == SyncFormat.ComparableUpdatedAt(ey)
                    && (ex.UpdatedBy ?? deviceId) == (ey.UpdatedBy ?? deviceId);
            }

            return ops.Encode(x, deviceId).AsSpan().SequenceEqual(ops.Encode(y, deviceId));
        }
    }
}
