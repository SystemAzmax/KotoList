using System.Text;
using KotoList.Core.Models;

namespace KotoList.Sync.Tests;

/// <summary>
/// 同期の処理（<see cref="SyncService"/>）。2 つのデータベースを 2 台の端末とし、同じ一時フォルダーを同期フォルダーにする（同期の形式 6 章）。
/// </summary>
public sealed class SyncServiceTests : IAsyncLifetime
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "KotoList.Sync.Tests", Guid.NewGuid().ToString("N"));
    private readonly TestClock clock = new();
    private TestDevice a = null!;
    private TestDevice b = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string SyncFolder => Path.Combine(root, "OneDrive", "Apps", "KotoList", "sync");

    public async ValueTask InitializeAsync()
    {
        a = await TestDevice.CreateAsync(SyncFolder, Path.Combine(root, "a", SyncDeviceStateStore.FileName), clock, "タスク");
        clock.Advance(TimeSpan.FromMinutes(1));
        b = await TestDevice.CreateAsync(SyncFolder, Path.Combine(root, "b", SyncDeviceStateStore.FileName), clock, "Tasks");
        clock.Advance(TimeSpan.FromMinutes(1));
    }

    public async ValueTask DisposeAsync()
    {
        await a.DisposeAsync();
        await b.DisposeAsync();
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task 受け取った変更を保存したあとに書き出しに失敗しても_端末の中が変わったことを知らせる()
    {
        var list = (await a.GetListsAsync())[0];
        var x = await a.Tasks.AddTaskAsync(list.Id, "X", ct: Ct);
        var y = await a.Tasks.AddTaskAsync(list.Id, "Y", ct: Ct);
        await a.EnableAndSyncAsync();
        Later();
        await b.EnableAndSyncAsync();
        Later();
        await a.Tasks.SetNoteAsync(y.Id, "A のメモ", Ct);
        await a.SyncAsync();
        Later();
        await b.Tasks.SetNoteAsync(x.Id, "B のメモ", Ct);
        Later();

        // B が書き出すファイルを、ほかのアプリが開いている
        var file = Directory.GetFiles(SyncFolder, "*", SearchOption.AllDirectories)
            .Single(f => Path.GetFileName(f).Contains(x.Id.ToString(), StringComparison.OrdinalIgnoreCase));
        SyncOutcome failed;
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            failed = await b.SyncAsync();
        }

        (failed.Kind, failed.LocalDataChanged).ShouldBe((SyncOutcomeKind.Failed, true));
        (await b.Items.GetAsync(y.Id, Ct))!.Note.ShouldBe("A のメモ");

        // 次の同期で書き出す。受け取るものは、もう無い
        var next = await b.SyncAsync();
        (next.Kind, next.LocalDataChanged).ShouldBe((SyncOutcomeKind.Synced, false));
        await a.SyncAsync();
        (await a.Items.GetAsync(x.Id, Ct))!.Note.ShouldBe("B のメモ");
    }

    [Fact]
    public async Task キーが同じ2つの間にタスクを動かしても_ほかのタスクへのほかの端末の変更は消えない()
    {
        var list = (await a.GetListsAsync())[0];
        var first = await a.Tasks.AddTaskAsync(list.Id, "先頭", ct: Ct);
        await a.EnableAndSyncAsync();
        Later();
        await b.EnableAndSyncAsync();
        Later();

        // 2 台が同期の前に 1 件ずつ足すと、キーが同じになる
        var x = await a.Tasks.AddTaskAsync(list.Id, "X", ct: Ct);
        Later();
        var y = await b.Tasks.AddTaskAsync(list.Id, "Y", ct: Ct);
        y.SortKey.ShouldBe(x.SortKey);
        await a.SyncAsync();
        await b.SyncAsync();
        await a.SyncAsync();
        Later();
        var last = await a.Tasks.AddTaskAsync(list.Id, "最後", ct: Ct);
        var moved = await a.Tasks.AddTaskAsync(list.Id, "動かす", ct: Ct);
        await a.SyncAsync();
        await b.SyncAsync();
        Later();

        // B が変えて、まだ同期していない間に、A が並べ替える
        await b.Tasks.SetNoteAsync(first.Id, "B のメモ 1", Ct);
        await b.Tasks.SetNoteAsync(x.Id, "B のメモ 2", Ct);
        await b.Tasks.SetNoteAsync(last.Id, "B のメモ 3", Ct);
        Later();
        var changed = await a.Tasks.ReorderTasksAsync(moved.Id, [first.Id, x.Id, moved.Id, y.Id, last.Id], Ct);
        changed.Select(t => t.Title).ShouldBe(["動かす", "Y"]);
        await a.SyncAsync();
        await b.SyncAsync();
        await a.SyncAsync();

        foreach (var device in new[] { a, b })
        {
            var tasks = await device.Items.GetByListAsync(list.Id, Ct);
            tasks.Select(t => t.Title).ShouldBe(["先頭", "X", "動かす", "Y", "最後"]);
            tasks.Select(t => t.Note).ShouldBe(["B のメモ 1", "B のメモ 2", null, null, "B のメモ 3"]);
        }
    }

    // ---- 始め方（3.8） ----

    [Fact]
    public async Task 二台目で同期を始めると_一台目のリストとタスクを受け取り_既定のリストは1つになる()
    {
        var shopping = await a.Tasks.CreateListAsync("買い物", Ct);
        await a.Tasks.AddTaskAsync(shopping.Id, "牛乳", ct: Ct);
        (await a.EnableAndSyncAsync()).Kind.ShouldBe(SyncOutcomeKind.Synced);
        Later();

        // B は既定のリストしか無いので、始め方を聞かない
        var outcome = await b.EnableAndSyncAsync();

        outcome.Kind.ShouldBe(SyncOutcomeKind.Synced);
        outcome.LocalDataChanged.ShouldBeTrue();
        (await b.GetListsAsync()).Select(l => l.Name).ShouldBe(["タスク", "買い物"]);
        (await b.GetTasksAsync()).ShouldHaveSingleItem().Title.ShouldBe("牛乳");

        // A にも既定のリストは 1 つだけ
        Later();
        await a.SyncAsync();
        (await a.GetListsAsync()).Count(l => l.IsDefault).ShouldBe(1);
    }

    [Fact]
    public async Task 既定のリストのタスクは_まとめた既定のリストに移る()
    {
        await a.EnableAndSyncAsync();
        Later();
        var bDefault = (await b.GetListsAsync()).Single();
        await b.Tasks.AddTaskAsync(bDefault.Id, "B のタスク", ct: Ct);

        // B にデータがあるが、同期フォルダーには既定のリストしか無いので聞かない
        (await b.EnableAndSyncAsync()).Kind.ShouldBe(SyncOutcomeKind.Synced);
        Later();
        await a.SyncAsync();

        var aDefault = (await a.GetListsAsync()).Single();
        aDefault.Name.ShouldBe("タスク");
        (await a.GetTasksAsync()).ShouldHaveSingleItem().ListId.ShouldBe(aDefault.Id);
        (await b.GetListsAsync()).ShouldHaveSingleItem().Id.ShouldBe(aDefault.Id);
    }

    [Fact]
    public async Task 両方にデータがあれば始め方を聞き_選ぶまで何も変えない()
    {
        await a.Tasks.AddTaskAsync((await a.GetListsAsync())[0].Id, "A のタスク", ct: Ct);
        await a.EnableAndSyncAsync();
        Later();
        await b.Tasks.AddTaskAsync((await b.GetListsAsync())[0].Id, "B のタスク", ct: Ct);

        var outcome = await b.EnableAndSyncAsync();

        outcome.Kind.ShouldBe(SyncOutcomeKind.StartModeRequired);
        outcome.StartPrompt.ShouldBe(new SyncStartPrompt(1, 1, 1, 1));
        (await b.GetTasksAsync()).ShouldHaveSingleItem().Title.ShouldBe("B のタスク");

        (await b.SyncAsync(new SyncRequest(SyncStartMode.Merge))).Kind.ShouldBe(SyncOutcomeKind.Synced);
        (await b.GetTasksAsync()).Select(t => t.Title).ShouldBe(["A のタスク", "B のタスク"], ignoreOrder: true);

        // 一度同期したら、もう聞かない
        (await b.SyncAsync()).Kind.ShouldBe(SyncOutcomeKind.Synced);
    }

    [Fact]
    public async Task 同期先のデータを使うを選ぶと_この端末だけのタスクは消える()
    {
        await a.Tasks.AddTaskAsync((await a.GetListsAsync())[0].Id, "A のタスク", ct: Ct);
        await a.EnableAndSyncAsync();
        Later();
        await b.Tasks.CreateListAsync("B のリスト", Ct);
        (await b.EnableAndSyncAsync()).Kind.ShouldBe(SyncOutcomeKind.StartModeRequired);

        await b.SyncAsync(new SyncRequest(SyncStartMode.UseRemote));

        (await b.GetListsAsync()).Select(l => l.Name).ShouldBe(["タスク"]);
        (await b.GetTasksAsync()).ShouldHaveSingleItem().Title.ShouldBe("A のタスク");
    }

    [Fact]
    public async Task この端末のデータを使うを選ぶと_ほかの端末のタスクは消える()
    {
        await a.Tasks.AddTaskAsync((await a.GetListsAsync())[0].Id, "A のタスク", ct: Ct);
        await a.EnableAndSyncAsync();
        Later();
        await b.Tasks.AddTaskAsync((await b.GetListsAsync())[0].Id, "B のタスク", ct: Ct);
        await b.EnableAndSyncAsync();

        await b.SyncAsync(new SyncRequest(SyncStartMode.UseLocal));
        Later();
        await a.SyncAsync();

        (await a.GetTasksAsync()).ShouldHaveSingleItem().Title.ShouldBe("B のタスク");
        (await a.GetListsAsync()).ShouldHaveSingleItem().Name.ShouldBe("Tasks");
    }

    [Fact]
    public async Task バックアップを読み込んだあとの同期は_この端末のデータを使う()
    {
        await a.EnableAndSyncAsync();
        Later();
        await b.EnableAndSyncAsync();
        Later();
        var list = (await a.GetListsAsync())[0];
        await a.Tasks.AddTaskAsync(list.Id, "バックアップに無いタスク", ct: Ct);
        await a.SyncAsync();
        Later();

        await b.Sync.UseLocalDataOnNextSyncAsync(Ct);
        (await b.SyncAsync()).Kind.ShouldBe(SyncOutcomeKind.Synced);
        Later();
        await a.SyncAsync();

        (await a.GetTasksAsync()).ShouldBeEmpty();
        (await b.GetTasksAsync()).ShouldBeEmpty();

        // 次からはふつうに同期する
        Later();
        await b.Tasks.AddTaskAsync(list.Id, "あとで足した", ct: Ct);
        await b.SyncAsync();
        await a.SyncAsync();
        (await a.GetTasksAsync()).ShouldHaveSingleItem().Title.ShouldBe("あとで足した");
    }

    // ---- ふだんの同期 ----

    [Fact]
    public async Task 変えたものが届き_通知を予約し直す()
    {
        var (listId, taskId) = await StartBothWithTaskAsync();
        await a.Tasks.RenameTaskAsync(taskId, "変えた", Ct);
        await a.Tasks.SetReminderAsync(taskId, clock.UtcNow.AddDays(1), Ct);
        await a.Tasks.AddStepAsync(taskId, "ステップ", Ct);
        await a.SyncAsync();
        Later();

        var outcome = await b.SyncAsync();

        outcome.LocalDataChanged.ShouldBeTrue();
        var received = (await b.GetTasksAsync()).ShouldHaveSingleItem();
        received.Title.ShouldBe("変えた");
        received.ListId.ShouldBe(listId);
        (await b.Steps.GetByTaskAsync(taskId, Ct)).ShouldHaveSingleItem().Title.ShouldBe("ステップ");
        b.Reminders.Scheduled.ShouldContain(taskId);

        // 完了にすると、通知を取り消す
        Later();
        await a.Tasks.SetCompletedAsync(taskId, true, Ct);
        await a.SyncAsync();
        await b.SyncAsync();
        b.Reminders.Scheduled.ShouldNotContain(taskId);
    }

    [Fact]
    public async Task 何も変わっていなければ_端末の中も同期フォルダーも変えない()
    {
        await StartBothWithTaskAsync();
        var before = ReadFolder();
        Later();

        var outcome = await b.SyncAsync();

        outcome.LocalDataChanged.ShouldBeFalse();
        ReadFolder().ShouldBe(before);
    }

    [Fact]
    public async Task 同じタスクを両方で変えたら_後で変えたほうになる()
    {
        var (_, taskId) = await StartBothWithTaskAsync();
        await b.Tasks.RenameTaskAsync(taskId, "B で先に変えた", Ct);
        Later();
        await a.Tasks.RenameTaskAsync(taskId, "A で後に変えた", Ct);

        await b.SyncAsync();
        await a.SyncAsync();
        await b.SyncAsync();

        (await a.GetTasksAsync()).Single().Title.ShouldBe("A で後に変えた");
        (await b.GetTasksAsync()).Single().Title.ShouldBe("A で後に変えた");
    }

    [Fact]
    public async Task リストの削除が届き_中のタスクも消える()
    {
        var shopping = await a.Tasks.CreateListAsync("買い物", Ct);
        var task = await a.Tasks.AddTaskAsync(shopping.Id, "牛乳", ct: Ct);
        await a.Tasks.SetReminderAsync(task.Id, clock.UtcNow.AddDays(1), Ct);
        var noReminder = await a.Tasks.AddTaskAsync(shopping.Id, "パン", ct: Ct);
        await a.EnableAndSyncAsync();
        Later();
        await b.EnableAndSyncAsync();
        Later();

        await a.Tasks.DeleteListAsync(shopping.Id, Ct);
        await a.SyncAsync();
        await b.SyncAsync();

        (await b.GetListsAsync()).ShouldNotContain(l => l.Id == shopping.Id);
        (await b.GetTasksAsync()).ShouldBeEmpty();
        b.Reminders.Cancelled.ShouldContain(task.Id);

        // リマインダーが無かったタスクは、取り消さない
        b.Reminders.Cancelled.ShouldNotContain(noReminder.Id);
    }

    [Fact]
    public async Task 削除されたリストのタスクを削除のあとに変えていたら_既定のリストに残る()
    {
        var shopping = await a.Tasks.CreateListAsync("買い物", Ct);
        var task = await a.Tasks.AddTaskAsync(shopping.Id, "牛乳", ct: Ct);
        await a.EnableAndSyncAsync();
        Later();
        await b.EnableAndSyncAsync();
        Later();

        await a.Tasks.DeleteListAsync(shopping.Id, Ct);
        Later();
        await b.Tasks.RenameTaskAsync(task.Id, "オフラインで変えた", Ct);
        await a.SyncAsync();
        await b.SyncAsync();
        await a.SyncAsync();

        var defaultListId = (await a.GetListsAsync()).Single(l => l.IsDefault).Id;
        foreach (var device in new[] { a, b })
        {
            var kept = (await device.GetTasksAsync()).ShouldHaveSingleItem();
            kept.Title.ShouldBe("オフラインで変えた");
            kept.ListId.ShouldBe(defaultListId);
        }
    }

    [Fact]
    public async Task 繰り返しのタスクを両方で完了しても_次の回は1つになる()
    {
        var (_, taskId) = await StartBothWithTaskAsync();
        await a.Tasks.SetRecurrenceAsync(taskId, new RecurrenceRule(RecurrenceFrequency.Daily, 1, DaysOfWeek.None), Ct);
        await a.SyncAsync();
        await b.SyncAsync();
        Later();

        await a.Tasks.SetCompletedAsync(taskId, true, Ct);
        Later();
        await b.Tasks.SetCompletedAsync(taskId, true, Ct);
        await a.SyncAsync();
        await b.SyncAsync();
        await a.SyncAsync();

        (await a.GetTasksAsync()).Count.ShouldBe(2);
        (await b.GetTasksAsync()).Count.ShouldBe(2);
        (await a.GetTasksAsync()).Count(t => !t.IsCompleted).ShouldBe(1);
    }

    [Fact]
    public async Task その場に残した完了と_片付けたことを_ほかの端末に伝える()
    {
        var (_, taskId) = await StartBothWithTaskAsync();

        // B でチェックを入れて、その場に残す
        await b.Tasks.SetCompletedAsync(taskId, true, staysInPlace: true, Ct);
        await b.SyncAsync();
        await a.SyncAsync();

        var received = (await a.GetTasksAsync()).ShouldHaveSingleItem();
        received.IsCompleted.ShouldBeTrue();
        received.StaysInPlace.ShouldBeTrue();

        // A で「完了したタスクを片付ける」と、B でも完了済みに移る
        Later();
        await a.Tasks.MoveStayingInPlaceTasksAsync(Ct);
        await a.SyncAsync();
        await b.SyncAsync();

        var moved = (await b.GetTasksAsync()).ShouldHaveSingleItem();
        moved.IsCompleted.ShouldBeTrue();
        moved.StaysInPlace.ShouldBeFalse();
    }

    // ---- 90 日と、消された可能性があるもの（3.9） ----

    [Fact]
    public async Task 長く同期していなかった端末では_消された可能性があるものを聞き_選んだとおりにする()
    {
        var (_, taskId) = await StartBothWithTaskAsync();
        await a.Tasks.DeleteTaskAsync(taskId, Ct);
        await a.SyncAsync();

        // 90 日たつと、A は削除の記録を消す
        clock.Advance(SyncFormat.TombstoneRetention + TimeSpan.FromDays(1));
        await a.SyncAsync();
        Directory.GetFiles(Path.Combine(SyncFolder, SyncFormat.TasksDirectoryName)).ShouldBeEmpty();

        // B は削除を受け取らないうちに 90 日たった
        var outcome = await b.SyncAsync();

        outcome.Pending.ShouldBe(new SyncPendingSummary(0, 1, [new SyncPendingGroup("タスク", false, 1)]), new PendingComparer());
        (await b.GetTasksAsync()).ShouldHaveSingleItem();

        // 「あとで」なら何もしない。「すべて削除する」で消える
        (await b.SyncAsync()).Pending.ShouldNotBeNull();
        var deleted = await b.SyncAsync(new SyncRequest(PendingDecision: SyncPendingDecision.DeleteAll));
        deleted.Pending.ShouldBeNull();
        deleted.LocalDataChanged.ShouldBeTrue();
        (await b.GetTasksAsync()).ShouldBeEmpty();
        Directory.GetFiles(Path.Combine(SyncFolder, SyncFormat.TasksDirectoryName)).ShouldBeEmpty();
    }

    [Fact]
    public async Task 消された可能性があるものを戻すと_ほかの端末にも戻る()
    {
        var (_, taskId) = await StartBothWithTaskAsync();
        await a.Tasks.DeleteTaskAsync(taskId, Ct);
        await a.SyncAsync();
        clock.Advance(SyncFormat.TombstoneRetention + TimeSpan.FromDays(1));
        await a.SyncAsync();
        (await b.SyncAsync()).Pending.ShouldNotBeNull();

        await b.SyncAsync(new SyncRequest(PendingDecision: SyncPendingDecision.RestoreAll));
        Later();
        await a.SyncAsync();

        (await a.GetTasksAsync()).ShouldHaveSingleItem().Id.ShouldBe(taskId);
    }

    // ---- 失敗したとき（5 章） ----

    [Fact]
    public async Task 同期をオンにしていなければ何もしない()
    {
        (await a.SyncAsync()).Kind.ShouldBe(SyncOutcomeKind.Off);
        Directory.Exists(SyncFolder).ShouldBeFalse();
    }

    [Fact]
    public async Task OneDriveが無ければ知らせる()
    {
        a.FolderPath = null;

        (await a.EnableAndSyncAsync()).Kind.ShouldBe(SyncOutcomeKind.OneDriveNotFound);
        (await a.Sync.GetSettingsAsync(Ct)).ShouldBe(new SyncSettings(SyncTarget.OneDrive, null, null));
    }

    [Fact]
    public async Task iCloudDriveにことリストのフォルダーが無ければ知らせ_できたら同期する()
    {
        (await a.EnableAndSyncAsync(target: SyncTarget.ICloudDrive)).Kind.ShouldBe(SyncOutcomeKind.ICloudFolderNotFound);
        Directory.Exists(SyncFolder).ShouldBeFalse();

        a.ICloudFolderPath = SyncFolder + "-icloud";

        (await a.SyncAsync()).Kind.ShouldBe(SyncOutcomeKind.Synced);
        Directory.Exists(a.ICloudFolderPath).ShouldBeTrue();
        Directory.Exists(SyncFolder).ShouldBeFalse();
    }

    [Fact]
    public async Task 同期先を変えて戻しても_データは消えず_前の同期先のファイルも残る()
    {
        await a.Tasks.AddTaskAsync((await a.GetListsAsync())[0].Id, "A のタスク", ct: Ct);
        await a.EnableAndSyncAsync();
        var files = ReadFolder();
        a.ICloudFolderPath = SyncFolder + "-icloud";

        // 空の同期先に変えても、「ほかの端末で消された」とはみなさず、この端末のものを書く
        var moved = await a.EnableAndSyncAsync(target: SyncTarget.ICloudDrive);

        moved.Kind.ShouldBe(SyncOutcomeKind.Synced);
        moved.Pending.ShouldBeNull();
        (await a.GetTasksAsync()).ShouldHaveSingleItem().Title.ShouldBe("A のタスク");
        Directory.GetFiles(Path.Combine(a.ICloudFolderPath, SyncFormat.TasksDirectoryName)).ShouldHaveSingleItem();
        ReadFolder().ShouldBe(files);

        // 前の同期先に戻すと、両方にデータがあるので合わせ方を聞く
        (await a.EnableAndSyncAsync()).Kind.ShouldBe(SyncOutcomeKind.StartModeRequired);
        (await a.SyncAsync(new SyncRequest(StartMode: SyncStartMode.Merge))).Kind.ShouldBe(SyncOutcomeKind.Synced);
        (await a.GetTasksAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task 同じ同期先をもう一度選んでも_覚えたことを忘れない()
    {
        await a.EnableAndSyncAsync();
        var before = await a.Sync.GetSettingsAsync(Ct);

        await a.Sync.EnableAsync(SyncTarget.OneDrive, Ct);

        before.LastSyncedAt.ShouldNotBeNull();
        (await a.Sync.GetSettingsAsync(Ct)).ShouldBe(before);
    }

    [Fact]
    public async Task 同期フォルダーの形式が新しければ_何も書かずにアプリの更新を求める()
    {
        Directory.CreateDirectory(SyncFolder);
        File.WriteAllText(Path.Combine(SyncFolder, SyncFormat.FormatFileName), """{ "app": "KotoList", "formatVersion": 2 }""");
        await a.Tasks.CreateListAsync("買い物", Ct);

        (await a.EnableAndSyncAsync()).Kind.ShouldBe(SyncOutcomeKind.NeedsAppUpdate);

        Directory.GetDirectories(SyncFolder).ShouldBeEmpty();
    }

    [Fact]
    public async Task 読めないファイルは飛ばして続け_件数を返す()
    {
        await a.EnableAndSyncAsync();
        Directory.CreateDirectory(Path.Combine(SyncFolder, SyncFormat.TasksDirectoryName));
        File.WriteAllText(Path.Combine(SyncFolder, SyncFormat.TasksDirectoryName, SyncFormat.FileName(Guid.NewGuid())), "broken");

        var outcome = await a.SyncAsync();

        outcome.Kind.ShouldBe(SyncOutcomeKind.Synced);
        outcome.UnreadableFileCount.ShouldBe(1);
    }

    [Fact]
    public async Task 同期を切っても_データとファイルは残り_またオンにすると始め方から始める()
    {
        await a.Tasks.AddTaskAsync((await a.GetListsAsync())[0].Id, "A のタスク", ct: Ct);
        await a.EnableAndSyncAsync();
        var files = ReadFolder();

        await a.Sync.DisableAsync(Ct);

        (await a.Sync.GetSettingsAsync(Ct)).IsEnabled.ShouldBeFalse();
        (await a.GetTasksAsync()).ShouldHaveSingleItem();
        ReadFolder().ShouldBe(files);
        (await a.EnableAndSyncAsync()).Kind.ShouldBe(SyncOutcomeKind.StartModeRequired);
    }

    // ---- 内部 ----

    /// <summary>A でタスクを 1 つ作り、A と B で同期を始める。</summary>
    private async Task<(Guid ListId, Guid TaskId)> StartBothWithTaskAsync()
    {
        var list = (await a.GetListsAsync())[0];
        var task = await a.Tasks.AddTaskAsync(list.Id, "牛乳", ct: Ct);
        await a.EnableAndSyncAsync();
        Later();
        await b.EnableAndSyncAsync();
        Later();
        return (list.Id, task.Id);
    }

    /// <summary>時刻を少し進める（後で変えたものが新しくなるように）。</summary>
    private void Later() => clock.Advance(TimeSpan.FromSeconds(10));

    /// <summary>同期フォルダーのファイルの名前と中身。</summary>
    private Dictionary<string, string> ReadFolder() =>
        Directory.GetFiles(SyncFolder, "*", SearchOption.AllDirectories)
            .ToDictionary(p => Path.GetRelativePath(SyncFolder, p), p => Encoding.UTF8.GetString(File.ReadAllBytes(p)));

    /// <summary>まとめの中身で比べる（一覧は参照でなく中身で比べるため）。</summary>
    private sealed class PendingComparer : IEqualityComparer<SyncPendingSummary?>
    {
        public bool Equals(SyncPendingSummary? x, SyncPendingSummary? y) =>
            x is not null && y is not null
            && x.ListCount == y.ListCount
            && x.TaskCount == y.TaskCount
            && x.Groups.SequenceEqual(y.Groups);

        public int GetHashCode(SyncPendingSummary? obj) => 0;
    }
}
