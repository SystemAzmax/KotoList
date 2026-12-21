using KotoList.Core.Models;
using static KotoList.Sync.Tests.SyncTestData;

namespace KotoList.Sync.Tests;

/// <summary>合わせ方（同期の形式 3 章。<see cref="SyncMerge"/>）。</summary>
public class SyncMergeTests
{
    private static readonly Guid L1 = Id(1);
    private static readonly Guid L2 = Id(2);
    private static readonly Guid Task1 = Id(101);
    private static readonly Guid Task2 = Id(102);

    // ---- 3.1 の 2：採るほうの決め方 ----

    [Fact]
    public void 同期フォルダーにしかないものは取り込み_書かない()
    {
        var remoteList = List(L1, T1, Other);
        var remoteTask = Item(Task1, L1, T1, Other);

        var result = Merge(Local(), Remote([remoteList], [remoteTask]));

        result.ListsToApply.ShouldBe([remoteList]);
        result.TasksToApply.ShouldBe([remoteTask]);
        result.ListWrites.ShouldBeEmpty();
        result.TaskWrites.ShouldBeEmpty();
        result.ChangesLocalData.ShouldBeTrue();
    }

    [Fact]
    public void 端末の中にしかなく見たことがないものは_この端末で作ったものとして書く()
    {
        var list = List(L1, T1);
        var task = Item(Task1, L1, T1);

        var result = Merge(Local([list], [task]), Remote());

        result.ListWrites.ShouldBe([list]);
        result.TaskWrites.ShouldBe([task]);
        result.ListsToApply.ShouldBeEmpty();
        result.TasksToApply.ShouldBeEmpty();
        result.ChangesLocalData.ShouldBeFalse();
    }

    [Fact]
    public void 両方にあれば更新日時の新しいほうを採る()
    {
        var list = List(L1, T1);
        var newerRemoteTask = Item(Task1, L1, T3, Other, title: "向こうで変えた");
        var olderLocalTask = Item(Task1, L1, T2, title: "こちら");
        var newerLocalTask = Item(Task2, L1, T3, title: "こちらで変えた");
        var olderRemoteTask = Item(Task2, L1, T2, Other);

        var result = Merge(
            Local([list], [olderLocalTask, newerLocalTask]),
            Remote([List(L1, T1, Me)], [newerRemoteTask, olderRemoteTask]),
            Seen([L1], [Task1, Task2]));

        result.TasksToApply.ShouldBe([newerRemoteTask]);
        result.TaskWrites.ShouldBe([newerLocalTask]);
        result.ListWrites.ShouldBeEmpty();
    }

    [Fact]
    public void 更新日時が同じなら削除の記録を採る()
    {
        var local = Item(Task1, L1, T2);
        var remoteTombstone = Item(Task1, L1, T2, Other, deleted: true);

        var result = Merge(Local([List(L1, T1)], [local]), Remote([List(L1, T1, Me)], [remoteTombstone]));

        result.TasksToApply.ShouldBe([remoteTombstone]);
        result.TaskWrites.ShouldBeEmpty();
    }

    [Fact]
    public void 更新日時が同じで削除でもなければ_最後に変えた端末のIDが大きいほうを採る()
    {
        // この端末で変えたもの（UpdatedBy が null）は、この端末の ID で比べる
        var local = Item(Task1, L1, T2, title: "こちら");
        var smaller = Item(Task1, L1, T2, Other, title: "小さい端末");
        var bigger = Item(Task1, L1, T2, Bigger, title: "大きい端末");
        var lists = new[] { List(L1, T1) };
        var remoteLists = new[] { List(L1, T1, Me) };

        Merge(Local(lists, [local]), Remote(remoteLists, [smaller])).TaskWrites.ShouldBe([local]);
        Merge(Local(lists, [local]), Remote(remoteLists, [bigger])).TasksToApply.ShouldBe([bigger]);
    }

    [Fact]
    public void PrefersRemote_同期フォルダーのものに端末のIDが無ければ空の文字列として比べる()
    {
        var local = List(L1, T2);
        var remote = List(L1, T2, by: null);

        SyncMerge.PrefersRemote(local, remote, Me).ShouldBeFalse();
    }

    [Fact]
    public void 中身が同じなら保存も書き出しもしない()
    {
        var local = Item(Task1, L1, T2);
        var remote = Item(Task1, L1, T2, Me);

        var result = Merge(Local([List(L1, T1)], [local]), Remote([List(L1, T1, Me)], [remote]), Seen([L1], [Task1]));

        result.TasksToApply.ShouldBeEmpty();
        result.TaskWrites.ShouldBeEmpty();
        result.ListWrites.ShouldBeEmpty();
        result.ChangesLocalData.ShouldBeFalse();
    }

    [Fact]
    public void ステップが違えば中身が違うものとして扱う()
    {
        var step = new TaskStep { Id = Id(201), Title = "ステップ", SortKey = "n", CreatedAt = T1 };
        var local = Item(Task1, L1, T2, steps: step);
        var remote = Item(Task1, L1, T2, Bigger);

        var result = Merge(Local([List(L1, T1)], [local]), Remote([List(L1, T1, Me)], [remote]));

        result.TasksToApply.ShouldBe([remote]);
    }

    [Fact]
    public void 入力のリストとタスクは書き換えない()
    {
        var list = List(L2, T1, isDefault: true, created: T2);
        var task = Item(Task1, L2, T1);

        Merge(Local([list], [task]), Remote([List(L1, T1, Other, isDefault: true, created: T1)]));

        list.IsDeleted.ShouldBeFalse();
        task.Task.ListId.ShouldBe(L2);
        task.Task.UpdatedAt.ShouldBe(T1);
    }

    // ---- 3.1 の 1：読めなかったファイル ----

    [Fact]
    public void 読めなかったファイルのIDは_取り込みも書き出しもしない()
    {
        var local = Item(Task1, L1, T3);

        var result = Merge(
            Local([List(L1, T1)], [local]),
            Remote([List(L1, T1, Me)], unreadableTasks: [Task1]));

        result.TaskWrites.ShouldBeEmpty();
        result.TasksToApply.ShouldBeEmpty();
        result.Bookkeeping.SeenTaskIds.ShouldContain(Task1);
    }

    [Fact]
    public void 読めなかったリストのタスクは_取り込みも書き出しもせず_既定のリストにも移さない()
    {
        var defaultList = List(L2, T1, isDefault: true);
        var localTask = Item(Task1, L1, T3);
        var remoteTask = Item(Task2, L1, T3, Other);

        var result = Merge(
            Local([defaultList], [localTask]),
            Remote([List(L2, T1, Me, isDefault: true)], [remoteTask], unreadableLists: [L1]));

        result.TaskWrites.ShouldBeEmpty();
        result.TasksToApply.ShouldBeEmpty();
    }

    // ---- 削除の記録と 90 日 ----

    [Fact]
    public void 端末の中だけの削除の記録は_見たことがなければ書き_見たことがあれば消す()
    {
        var tombstone = Item(Task1, L1, T2, deleted: true);
        var lists = new[] { List(L1, T1) };
        var remoteLists = new[] { List(L1, T1, Me) };

        var notSeen = Merge(Local(lists, [tombstone]), Remote(remoteLists));
        notSeen.TaskWrites.ShouldBe([tombstone]);
        notSeen.TasksToPurge.ShouldBeEmpty();

        var seen = Merge(Local(lists, [tombstone]), Remote(remoteLists), Seen([L1], [Task1]));
        seen.TaskWrites.ShouldBeEmpty();
        seen.TasksToPurge.ShouldBe([Task1]);
        seen.ChangesLocalData.ShouldBeFalse();
    }

    [Fact]
    public void 端末の中に無いものの削除の記録は保存しない()
    {
        var result = Merge(Local(), Remote([List(L1, T2, Other, deleted: true)], [Item(Task1, L1, T2, Other, deleted: true)]));

        result.ListsToApply.ShouldBeEmpty();
        result.TasksToApply.ShouldBeEmpty();
    }

    [Fact]
    public void 削除から90日たった同期フォルダーの削除の記録は_端末の中と同期フォルダーから消す()
    {
        var expiredAt = Now - SyncFormat.TombstoneRetention;
        var local = Item(Task1, L1, expiredAt - TimeSpan.FromDays(1));
        var expired = Item(Task1, L1, expiredAt, Other, deleted: true);

        var result = Merge(Local([List(L1, T1)], [local]), Remote([List(L1, T1, Me)], [expired]), Seen([L1], [Task1]));

        // 消せるよう、先に削除の記録にしてから消す
        result.TasksToApply.ShouldBe([expired]);
        result.TasksToPurge.ShouldBe([Task1]);
        result.TaskRemovals.ShouldBe([Task1]);
    }

    [Fact]
    public void 削除から90日たっていない削除の記録は残す()
    {
        var notYet = Now - SyncFormat.TombstoneRetention + TimeSpan.FromMilliseconds(1);
        var tombstone = Item(Task1, L1, notYet, Other, deleted: true);

        var result = Merge(
            Local([List(L1, T1)], [Item(Task1, L1, notYet - TimeSpan.FromDays(1))]),
            Remote([List(L1, T1, Me)], [tombstone]),
            Seen([L1], [Task1]));

        result.TasksToApply.ShouldBe([tombstone]);
        result.TasksToPurge.ShouldBeEmpty();
        result.TaskRemovals.ShouldBeEmpty();
    }

    [Fact]
    public void 端末の中の削除の記録が90日たったら_端末の中と同期フォルダーから消す()
    {
        var expiredAt = Now - SyncFormat.TombstoneRetention;
        var local = List(L1, expiredAt, deleted: true);
        var remote = List(L1, expiredAt, Me, deleted: true);

        var result = Merge(Local([local]), Remote([remote]), Seen([L1]));

        result.ListsToPurge.ShouldBe([L1]);
        result.ListRemovals.ShouldBe([L1]);
        result.ListWrites.ShouldBeEmpty();
    }

    [Fact]
    public void 削除の記録どうしは_削除した日時と端末が同じなら同じものとする()
    {
        // 削除の記録のリストの ID が違っても（端末の中で前のリストのままにしたとき）、書き直さない
        var local = Item(Task1, L1, T2, Other, deleted: true);
        var remote = Item(Task1, L2, T2, Other, deleted: true);

        var result = Merge(Local([List(L1, T1)], [local]), Remote([List(L1, T1, Me)], [remote]), Seen([L1], [Task1]));

        result.TasksToApply.ShouldBeEmpty();
        result.TaskWrites.ShouldBeEmpty();
    }

    [Fact]
    public void 受け取った削除の記録のリストが端末の中に無ければ_端末の中の前のリストのまま保存する()
    {
        var local = Item(Task1, L1, T1);
        var remote = Item(Task1, L2, T2, Other, deleted: true);

        var result = Merge(Local([List(L1, T1)], [local]), Remote([List(L1, T1, Me)], [remote]), Seen([L1], [Task1]));

        var applied = result.TasksToApply.ShouldHaveSingleItem();
        applied.Task.IsDeleted.ShouldBeTrue();
        applied.Task.ListId.ShouldBe(L1);
    }

    // ---- 3.9：消された可能性があるもの ----

    [Fact]
    public void 見たことがあるのに同期フォルダーに無いものは_保留にして聞く()
    {
        var list = List(L1, T1, name: "買い物", sortKey: "m");
        var task = Item(Task1, L1, T1);
        var otherTask = Item(Task2, L2, T1);
        var defaultList = List(L2, T1, isDefault: true, name: "タスク", sortKey: "a");

        var result = Merge(
            Local([list, defaultList], [task, otherTask]),
            Remote([List(L2, T1, Me, isDefault: true, name: "タスク", sortKey: "a")]),
            Seen([L1, L2], [Task1, Task2]));

        result.ListWrites.ShouldBeEmpty();
        result.TaskWrites.ShouldBeEmpty();
        result.ListsToApply.ShouldBeEmpty();
        result.TasksToApply.ShouldBeEmpty();
        result.Bookkeeping.PendingListIds.ShouldBe([L1]);
        result.Bookkeeping.PendingTaskIds.ShouldBe([Task1, Task2], ignoreOrder: true);

        var pending = result.Pending.ShouldNotBeNull();
        pending.ListCount.ShouldBe(1);
        pending.TaskCount.ShouldBe(2);
        pending.Groups.ShouldBe(
        [
            new SyncPendingGroup("タスク", false, 1),
            new SyncPendingGroup("買い物", true, 1),
        ]);
    }

    [Fact]
    public void 保留中のものは_選ぶまで書き戻しも削除もしない()
    {
        var bookkeeping = Seen([L1], [Task1]);
        bookkeeping.PendingTaskIds.Add(Task1);

        var result = Merge(Local([List(L1, T1)], [Item(Task1, L1, T1)]), Remote([List(L1, T1, Me)]), bookkeeping);

        result.TaskWrites.ShouldBeEmpty();
        result.TasksToPurge.ShouldBeEmpty();
        result.Bookkeeping.PendingTaskIds.ShouldBe([Task1]);
    }

    [Fact]
    public void すべて削除するを選ぶと_端末の中から消し_同期フォルダーには何も書かない()
    {
        var bookkeeping = Seen([L1, L2], [Task1]);
        bookkeeping.PendingListIds.Add(L1);
        bookkeeping.PendingTaskIds.Add(Task1);

        var result = Merge(
            Local([List(L1, T1), List(L2, T1, isDefault: true)], [Item(Task1, L1, T1)]),
            Remote([List(L2, T1, Me, isDefault: true)]),
            bookkeeping,
            decision: SyncPendingDecision.DeleteAll);

        result.ListsToApply.ShouldHaveSingleItem().IsDeleted.ShouldBeTrue();
        result.TasksToApply.ShouldHaveSingleItem().Task.IsDeleted.ShouldBeTrue();
        result.ListsToPurge.ShouldBe([L1]);
        result.TasksToPurge.ShouldBe([Task1]);
        result.ListWrites.ShouldBeEmpty();
        result.TaskWrites.ShouldBeEmpty();
        result.Bookkeeping.PendingListIds.ShouldBeEmpty();
        result.Bookkeeping.PendingTaskIds.ShouldBeEmpty();
        result.Pending.ShouldBeNull();
    }

    [Fact]
    public void すべて戻すを選ぶと_今の日時とこの端末で書き戻す()
    {
        var bookkeeping = Seen([L1], [Task1]);
        bookkeeping.PendingTaskIds.Add(Task1);

        var result = Merge(
            Local([List(L1, T1)], [Item(Task1, L1, T1, Other)]),
            Remote([List(L1, T1, Me)]),
            bookkeeping,
            decision: SyncPendingDecision.RestoreAll);

        var written = result.TaskWrites.ShouldHaveSingleItem().Task;
        written.UpdatedAt.ShouldBe(Now);
        written.UpdatedBy.ShouldBeNull();
        result.TasksToApply.ShouldHaveSingleItem().Task.UpdatedAt.ShouldBe(Now);
        result.Bookkeeping.PendingTaskIds.ShouldBeEmpty();
    }

    [Fact]
    public void 選んだあとに新しく保留になったものには_選んだことを使わない()
    {
        // Task1 は前から保留、Task2 は今回はじめて見つかった
        var bookkeeping = Seen([L1], [Task1, Task2]);
        bookkeeping.PendingTaskIds.Add(Task1);

        var result = Merge(
            Local([List(L1, T1)], [Item(Task1, L1, T1), Item(Task2, L1, T1)]),
            Remote([List(L1, T1, Me)]),
            bookkeeping,
            decision: SyncPendingDecision.DeleteAll);

        result.TasksToPurge.ShouldBe([Task1]);
        result.Bookkeeping.PendingTaskIds.ShouldBe([Task2]);
    }

    [Fact]
    public void 保留中のものが同期フォルダーに現れたら_保留を外してふつうに合わせる()
    {
        var bookkeeping = Seen([L1], [Task1]);
        bookkeeping.PendingTaskIds.Add(Task1);
        var remote = Item(Task1, L1, T2, Other);

        var result = Merge(Local([List(L1, T1)], [Item(Task1, L1, T1)]), Remote([List(L1, T1, Me)], [remote]), bookkeeping);

        result.TasksToApply.ShouldBe([remote]);
        result.Bookkeeping.PendingTaskIds.ShouldBeEmpty();
        result.Pending.ShouldBeNull();
    }

    [Fact]
    public void 見たことがあるIDは_今回の同期フォルダーのIDに置き換える()
    {
        var result = Merge(
            Local(),
            Remote(
                [List(L1, T1, Other), List(L2, T1, Other, deleted: true)],
                [Item(Task1, L1, T1, Other)],
                unreadableTasks: [Task2]),
            Seen([Id(9)], [Id(99)]));

        result.Bookkeeping.SeenListIds.ShouldBe([L1, L2], ignoreOrder: true);
        result.Bookkeeping.SeenTaskIds.ShouldBe([Task1, Task2], ignoreOrder: true);
    }

    // ---- 3.4：既定のリスト ----

    [Fact]
    public void 既定のリストが2つになったら_作成日時の古いほうにまとめる()
    {
        var mine = List(L2, T1, isDefault: true, name: "タスク", created: T2);
        var mineTask = Item(Task1, L2, T1);
        var theirs = List(L1, T1, Other, isDefault: true, name: "Tasks", created: T1);

        var result = Merge(Local([mine], [mineTask]), Remote([theirs]));

        // 残すほうは取り込み、まとめられたほうは削除の記録にして書く
        result.ListsToApply.Ids().ShouldBe([L1, L2]);
        var merged = result.ListWrites.ShouldHaveSingleItem();
        merged.Id.ShouldBe(L2);
        merged.IsDeleted.ShouldBeTrue();
        merged.UpdatedAt.ShouldBe(Now);
        merged.UpdatedBy.ShouldBeNull();

        // タスクは残すほうに移し、今の日時とこの端末で書く
        var moved = result.TaskWrites.ShouldHaveSingleItem().Task;
        moved.ListId.ShouldBe(L1);
        moved.UpdatedAt.ShouldBe(Now);
        moved.UpdatedBy.ShouldBeNull();
        result.TasksToApply.ShouldHaveSingleItem().Task.ListId.ShouldBe(L1);
    }

    [Fact]
    public void 既定のリストの作成日時が同じなら_IDの小さいほうにまとめる()
    {
        var mine = List(L2, T1, isDefault: true, created: T1);
        var theirs = List(L1, T1, Other, isDefault: true, created: T1);

        var result = Merge(Local([mine]), Remote([theirs]));

        result.ListWrites.ShouldHaveSingleItem().Id.ShouldBe(L2);
        result.ListWrites[0].IsDeleted.ShouldBeTrue();
    }

    [Fact]
    public void 既定のリストが1つなら何もしない()
    {
        var mine = List(L1, T1, isDefault: true);

        var result = Merge(Local([mine]), Remote([List(L1, T1, Me, isDefault: true)]), Seen([L1]));

        result.ListWrites.ShouldBeEmpty();
        result.ListsToApply.ShouldBeEmpty();
    }

    [Fact]
    public void まとめられた既定のリストのタスクでも_ファイルが読めなかったものは移さず書かない()
    {
        var mine = List(L2, T1, isDefault: true, created: T2);
        var unreadableTask = Item(Task1, L2, T1);
        var theirs = List(L1, T1, Other, isDefault: true, created: T1);

        var result = Merge(Local([mine], [unreadableTask]), Remote([theirs], unreadableTasks: [Task1]));

        result.TaskWrites.ShouldBeEmpty();
        result.TasksToApply.ShouldBeEmpty();
    }

    // ---- 3.5：削除されたリストのタスク ----

    [Fact]
    public void 削除されたリストのタスクでも_ファイルが読めなかったものは移さず書かない()
    {
        // ほかの PC がリストと中のタスクを削除したが、タスクのファイルだけ読めなかった。
        // 移して書くと、削除の記録を上書きして、消したタスクが戻ってしまう
        var result = Merge(
            Local([List(L1, T1), List(L2, T1, isDefault: true)], [Item(Task1, L1, T1)]),
            Remote([List(L1, T2, Other, deleted: true), List(L2, T1, Me, isDefault: true)], unreadableTasks: [Task1]),
            Seen([L1, L2], [Task1]));

        result.ListsToApply.ShouldHaveSingleItem().IsDeleted.ShouldBeTrue();
        result.TaskWrites.ShouldBeEmpty();
        result.TasksToApply.ShouldBeEmpty();
    }

    [Fact]
    public void 削除されたリストのタスクを削除より後に変えていたら_既定のリストに移す()
    {
        var defaultList = List(L2, T1, isDefault: true);
        var editedTask = Item(Task1, L1, T3, title: "削除のあとで変えた");

        var result = Merge(
            Local([List(L1, T1), defaultList], [editedTask]),
            Remote([List(L1, T2, Other, deleted: true), List(L2, T1, Me, isDefault: true)], [Item(Task1, L1, T2, Other, deleted: true)]),
            Seen([L1, L2], [Task1]));

        result.ListsToApply.ShouldHaveSingleItem().IsDeleted.ShouldBeTrue();
        var moved = result.TaskWrites.ShouldHaveSingleItem().Task;
        moved.ListId.ShouldBe(L2);
        moved.IsDeleted.ShouldBeFalse();
        moved.UpdatedAt.ShouldBe(Now);
        result.TasksToApply.ShouldHaveSingleItem().Task.ListId.ShouldBe(L2);
    }

    [Fact]
    public void どこにも無いリストを指す受け取ったタスクは_既定のリストに移す()
    {
        var remoteTask = Item(Task1, Id(9), T2, Other);

        var result = Merge(
            Local([List(L2, T1, isDefault: true)]),
            Remote([List(L2, T1, Me, isDefault: true)], [remoteTask]),
            Seen([L2]));

        var applied = result.TasksToApply.ShouldHaveSingleItem().Task;
        applied.ListId.ShouldBe(L2);
        result.TaskWrites.ShouldHaveSingleItem().Task.ListId.ShouldBe(L2);
    }

    [Fact]
    public void リストを削除して中のタスクも削除の記録になっていれば_そのまま受け取る()
    {
        var result = Merge(
            Local([List(L1, T1), List(L2, T1, isDefault: true)], [Item(Task1, L1, T1)]),
            Remote(
                [List(L1, T2, Other, deleted: true), List(L2, T1, Me, isDefault: true)],
                [Item(Task1, L1, T2, Other, deleted: true)]),
            Seen([L1, L2], [Task1]));

        result.TasksToApply.ShouldHaveSingleItem().Task.IsDeleted.ShouldBeTrue();
        result.TaskWrites.ShouldBeEmpty();
    }

    // ---- 3.6：繰り返しの次の回 ----

    [Fact]
    public void 繰り返しの次の回を2台で作ったら_同じIDなので後に作ったほうの1つになる()
    {
        var nextId = Core.Domain.DeterministicId.ForNextOccurrence(Task1);
        var mine = Item(nextId, L1, T2, title: "次の回");
        var theirs = Item(nextId, L1, T3, Other, title: "次の回");

        var result = Merge(Local([List(L1, T1)], [mine]), Remote([List(L1, T1, Me)], [theirs]));

        result.TasksToApply.ShouldBe([theirs]);
        result.TaskWrites.ShouldBeEmpty();
    }

    // ---- 3.8：始め方 ----

    [Fact]
    public void 合わせるを選ぶと_覚えたIDを使わずに合わせる()
    {
        var local = Item(Task1, L1, T1);

        var result = Merge(
            Local([List(L1, T1)], [local]),
            Remote([List(L1, T1, Me)]),
            Seen([L1], [Task1]),
            startMode: SyncStartMode.Merge);

        result.TaskWrites.ShouldBe([local]);
        result.Bookkeeping.PendingTaskIds.ShouldBeEmpty();
    }

    [Fact]
    public void 同期先のデータを使うを選ぶと_この端末だけのものを消し_同期先のものを取り込む()
    {
        var localOnly = Item(Task1, L1, T3);
        var both = Item(Task2, L1, T3, title: "こちらが新しい");
        var remoteBoth = Item(Task2, L1, T1, Other, title: "同期先");

        var result = Merge(
            Local([List(L1, T1)], [localOnly, both]),
            Remote([List(L1, T1, Other)], [remoteBoth]),
            startMode: SyncStartMode.UseRemote);

        result.TasksToApply.Ids().ShouldBe([Task1, Task2]);
        result.TasksToApply[0].Task.IsDeleted.ShouldBeTrue();
        result.TasksToApply[1].ShouldBe(remoteBoth);
        result.TasksToPurge.ShouldBe([Task1]);
        result.TaskWrites.ShouldBeEmpty();
        result.ListWrites.ShouldBeEmpty();
    }

    [Fact]
    public void 同期先のデータを使うを選んでも_同期先に既定のリストが無ければこの端末の既定のリストを残す()
    {
        var defaultList = List(L2, T1, isDefault: true);

        var result = Merge(
            Local([defaultList]),
            Remote([List(L1, T1, Other)], [Item(Task1, L1, T1, Other)]),
            startMode: SyncStartMode.UseRemote);

        result.ListsToPurge.ShouldBeEmpty();
        result.ListWrites.ShouldBe([defaultList]);
    }

    [Fact]
    public void この端末のデータを使うを選ぶと_今の日時で書き_同期先だけのものは削除の記録にする()
    {
        var local = Item(Task1, L1, T1);
        var remoteOnly = Item(Task2, L1, T3, Other);
        var localTombstoneNotInFolder = Item(Id(103), L1, T1, deleted: true);

        var result = Merge(
            Local([List(L1, T1)], [local, localTombstoneNotInFolder]),
            Remote([List(L1, T3, Other, name: "向こうで変えた")], [remoteOnly]),
            startMode: SyncStartMode.UseLocal);

        result.ListWrites.ShouldHaveSingleItem().UpdatedAt.ShouldBe(Now);
        result.ListWrites[0].Name.ShouldBe("リスト");
        result.TaskWrites.Ids().ShouldBe([Task1, Task2]);
        result.TaskWrites[0].Task.UpdatedAt.ShouldBe(Now);
        result.TaskWrites[1].Task.IsDeleted.ShouldBeTrue();
        result.TaskWrites[1].Task.UpdatedAt.ShouldBe(Now);

        // 受け取らない削除の記録は保存しない。同期フォルダーに無い削除の記録は消す
        result.TasksToApply.Ids().ShouldBe([Task1]);
        result.TasksToPurge.ShouldBe([Id(103)]);
    }

    [Fact]
    public void この端末のデータを使うでも_読めなかったファイルは上書きしない()
    {
        var result = Merge(
            Local([List(L1, T1)], [Item(Task1, L1, T1)]),
            Remote([List(L1, T1, Me)], unreadableTasks: [Task1, Task2]),
            startMode: SyncStartMode.UseLocal);

        result.TaskWrites.ShouldBeEmpty();
    }

    // ---- 3.8：データがあるか ----

    [Fact]
    public void HasUserData_既定のリストだけならデータが無いとみなす()
    {
        SyncMerge.HasUserData([List(L1, T1, isDefault: true)], []).ShouldBeFalse();
        SyncMerge.HasUserData([List(L1, T1, isDefault: true), List(L2, T1, deleted: true)], [Item(Task1, L1, T1, deleted: true)]).ShouldBeFalse();
        SyncMerge.HasUserData([List(L1, T1, isDefault: true), List(L2, T1)], []).ShouldBeTrue();
        SyncMerge.HasUserData([List(L1, T1, isDefault: true)], [Item(Task1, L1, T1)]).ShouldBeTrue();
    }
}
