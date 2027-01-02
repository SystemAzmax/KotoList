using KotoList.Core.Models;
using KotoList.Data.Local.Repositories;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Tests;

/// <summary>同期のための読み書き（<see cref="SyncRepository"/>）と、同期に備えた更新日時・最後に変えた端末の扱い。</summary>
public sealed class SyncRepositoryTests : IAsyncLifetime
{
    private static readonly Guid OtherDevice = Guid.Parse("11111111-2222-4333-8444-555555555555");
    private static readonly DateTimeOffset RemoteCreated = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset RemoteUpdated = new(2026, 12, 5, 0, 0, 0, TimeSpan.Zero);

    private readonly TestClock clock = new();
    private TestDatabase db = null!;
    private TaskListRepository lists = null!;
    private TaskItemRepository items = null!;
    private TaskStepRepository steps = null!;
    private SyncRepository sync = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        db = await TestDatabase.CreateAsync(clock);
        lists = new TaskListRepository(db, clock);
        items = new TaskItemRepository(db, clock);
        steps = new TaskStepRepository(db, clock);
        sync = new SyncRepository(db);
    }

    public ValueTask DisposeAsync() => db.DisposeAsync();

    // ---- ふだんの保存 ----

    [Fact]
    public async Task ふだんの保存では_最後に変えた端末をこの端末にする()
    {
        var (list, task) = await ApplyRemoteListAndTaskAsync();

        task.Title = "変えた";
        await items.UpsertAsync(task, Ct);
        list.Name = "変えた";
        await lists.UpsertAsync(list, Ct);

        var savedTask = await items.GetAsync(task.Id, Ct);
        savedTask!.UpdatedBy.ShouldBeNull();
        savedTask.UpdatedAt.ShouldBe(clock.UtcNow);
        savedTask.CreatedAt.ShouldBe(RemoteCreated);
        (await lists.GetAsync(list.Id, Ct))!.UpdatedBy.ShouldBeNull();
    }

    [Fact]
    public async Task 論理削除では_最後に変えた端末をこの端末にする()
    {
        var (_, task) = await ApplyRemoteListAndTaskAsync();

        await items.SoftDeleteAsync(task.Id, Ct);

        var deleted = (await sync.ReadAllAsync(Ct)).Tasks.Single(r => r.Task.Id == task.Id).Task;
        deleted.IsDeleted.ShouldBeTrue();
        deleted.UpdatedBy.ShouldBeNull();
        deleted.UpdatedAt.ShouldBe(clock.UtcNow);
    }

    [Fact]
    public async Task ステップを足す_変える_消すと_親のタスクも変わったことになる()
    {
        var (_, task) = await ApplyRemoteListAndTaskAsync();

        clock.UtcNow = clock.UtcNow.AddMinutes(1);
        var step = new TaskStep { TaskId = task.Id, Title = "1", SortKey = "V" };
        await steps.UpsertAsync(step, Ct);
        var afterAdd = await items.GetAsync(task.Id, Ct);
        afterAdd!.UpdatedAt.ShouldBe(clock.UtcNow);
        afterAdd.UpdatedBy.ShouldBeNull();

        clock.UtcNow = clock.UtcNow.AddMinutes(1);
        step.IsCompleted = true;
        await steps.UpsertAsync(step, Ct);
        (await items.GetAsync(task.Id, Ct))!.UpdatedAt.ShouldBe(clock.UtcNow);

        clock.UtcNow = clock.UtcNow.AddMinutes(1);
        await steps.SoftDeleteAsync(step.Id, Ct);
        (await items.GetAsync(task.Id, Ct))!.UpdatedAt.ShouldBe(clock.UtcNow);
    }

    [Fact]
    public async Task 削除したタスクを作成日時の無いオブジェクトで作り直しても_作成日時は残る()
    {
        var list = new TaskList { Name = "L", SortKey = "V" };
        await lists.UpsertAsync(list, Ct);
        var task = new TaskItem { ListId = list.Id, Title = "A", SortKey = "V" };
        await items.UpsertAsync(task, Ct);
        var createdAt = clock.UtcNow;
        await items.SoftDeleteAsync(task.Id, Ct);

        clock.UtcNow = clock.UtcNow.AddDays(1);
        await items.UpsertAsync(new TaskItem { Id = task.Id, ListId = list.Id, Title = "A2", SortKey = "V" }, Ct);

        var revived = await items.GetAsync(task.Id, Ct);
        revived.ShouldNotBeNull();
        revived.Title.ShouldBe("A2");
        revived.CreatedAt.ShouldBe(createdAt);
        revived.UpdatedAt.ShouldBe(clock.UtcNow);
    }

    // ---- ReadAll ----

    [Fact]
    public async Task ReadAll_削除の記録も返し_ステップは論理削除していないものだけ()
    {
        var list = new TaskList { Name = "L", SortKey = "V" };
        var deletedList = new TaskList { Name = "消す", SortKey = "W" };
        await lists.UpsertAsync(list, Ct);
        await lists.UpsertAsync(deletedList, Ct);
        var task = new TaskItem { ListId = list.Id, Title = "A", SortKey = "V" };
        var deletedTask = new TaskItem { ListId = list.Id, Title = "B", SortKey = "W" };
        await items.UpsertAsync(task, Ct);
        await items.UpsertAsync(deletedTask, Ct);
        var keptStep = new TaskStep { TaskId = task.Id, Title = "残す", SortKey = "V" };
        var removedStep = new TaskStep { TaskId = task.Id, Title = "消す", SortKey = "W" };
        await steps.UpsertAsync(keptStep, Ct);
        await steps.UpsertAsync(removedStep, Ct);
        await steps.UpsertAsync(new TaskStep { TaskId = deletedTask.Id, Title = "x", SortKey = "V" }, Ct);
        await steps.SoftDeleteAsync(removedStep.Id, Ct);
        await items.SoftDeleteAsync(deletedTask.Id, Ct);
        await lists.SoftDeleteAsync(deletedList.Id, Ct);

        var snapshot = await sync.ReadAllAsync(Ct);

        snapshot.Lists.Select(l => (l.Id, l.IsDeleted)).ShouldBe([(list.Id, false), (deletedList.Id, true)], ignoreOrder: true);
        var byId = snapshot.Tasks.ToDictionary(r => r.Task.Id);
        byId[task.Id].Steps.Select(s => s.Id).ShouldBe([keptStep.Id]);
        byId[deletedTask.Id].Task.IsDeleted.ShouldBeTrue();
        byId[deletedTask.Id].Steps.ShouldBeEmpty();
    }

    // ---- Apply ----

    [Fact]
    public async Task Apply_受け取った値を書き換えずに保存する()
    {
        var (list, task) = await ApplyRemoteListAndTaskAsync();

        var savedList = await lists.GetAsync(list.Id, Ct);
        savedList!.CreatedAt.ShouldBe(RemoteCreated);
        savedList.UpdatedAt.ShouldBe(RemoteUpdated);
        savedList.UpdatedBy.ShouldBe(OtherDevice);
        var savedTask = await items.GetAsync(task.Id, Ct);
        savedTask!.Title.ShouldBe("A");
        savedTask.CreatedAt.ShouldBe(RemoteCreated);
        savedTask.UpdatedAt.ShouldBe(RemoteUpdated);
        savedTask.UpdatedBy.ShouldBe(OtherDevice);
    }

    [Fact]
    public async Task Apply_ステップを受け取ったものに置き換える()
    {
        var (_, task) = await ApplyRemoteListAndTaskAsync();
        var kept = new TaskStep { TaskId = task.Id, Title = "変える前", SortKey = "V" };
        var removed = new TaskStep { TaskId = task.Id, Title = "無くなる", SortKey = "W" };
        await steps.UpsertAsync(kept, Ct);
        await steps.UpsertAsync(removed, Ct);

        var newer = RemoteUpdated.AddDays(1);
        var remoteTask = Remote(new TaskItem { Id = task.Id, ListId = task.ListId, Title = "A", SortKey = "V" }, newer);
        var added = new TaskStep { Id = Guid.NewGuid(), Title = "増えた", SortKey = "X", CreatedAt = RemoteCreated };
        var changed = new TaskStep { Id = kept.Id, Title = "変えた後", IsCompleted = true, SortKey = "U", CreatedAt = RemoteCreated };
        await sync.ApplyAsync([], [new SyncTaskRecord(remoteTask, [changed, added])], Ct);

        var current = await steps.GetByTaskAsync(task.Id, Ct);
        current.Select(s => (s.Id, s.Title, s.IsCompleted, s.SortKey))
            .ShouldBe([(kept.Id, "変えた後", true, "U"), (added.Id, "増えた", false, "X")]);
        current.ShouldAllBe(s => s.UpdatedAt == newer && s.CreatedAt == RemoteCreated);
        (await items.GetAsync(task.Id, Ct))!.UpdatedAt.ShouldBe(newer);

        // 無くなったステップは、削除の記録を残さずに消す
        await using var context = db.CreateDbContext();
        (await context.Steps.IgnoreQueryFilters().AnyAsync(s => s.Id == removed.Id, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Apply_削除の記録を受け取ると_ふだんの読み込みでは見えなくなり_ステップも消える()
    {
        var (_, task) = await ApplyRemoteListAndTaskAsync();
        await steps.UpsertAsync(new TaskStep { TaskId = task.Id, Title = "1", SortKey = "V" }, Ct);

        var deletedAt = RemoteUpdated.AddDays(1);
        var tombstone = Remote(new TaskItem { Id = task.Id, ListId = task.ListId, Title = "", IsDeleted = true, DeletedAt = deletedAt }, deletedAt);
        await sync.ApplyAsync([], [new SyncTaskRecord(tombstone, [])], Ct);

        (await items.GetAsync(task.Id, Ct)).ShouldBeNull();
        var read = (await sync.ReadAllAsync(Ct)).Tasks.Single(r => r.Task.Id == task.Id);
        read.Task.IsDeleted.ShouldBeTrue();
        read.Task.DeletedAt.ShouldBe(deletedAt);
        await using var context = db.CreateDbContext();
        (await context.Steps.IgnoreQueryFilters().AnyAsync(s => s.TaskId == task.Id, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Apply_削除の記録を受け取ったあと_ふつうのタスクを受け取ると戻る()
    {
        var (_, task) = await ApplyRemoteListAndTaskAsync();
        var deletedAt = RemoteUpdated.AddDays(1);
        await sync.ApplyAsync([], [new SyncTaskRecord(Remote(new TaskItem { Id = task.Id, ListId = task.ListId, IsDeleted = true, DeletedAt = deletedAt }, deletedAt), [])], Ct);

        var restored = Remote(new TaskItem { Id = task.Id, ListId = task.ListId, Title = "戻った", SortKey = "V" }, deletedAt.AddDays(1));
        await sync.ApplyAsync([], [new SyncTaskRecord(restored, [])], Ct);

        (await items.GetAsync(task.Id, Ct))!.Title.ShouldBe("戻った");
    }

    // ---- Purge ----

    [Fact]
    public async Task Purge_削除の記録だけを消し_タスクが属しているリストは残す()
    {
        var keptList = new TaskList { Name = "タスクあり", SortKey = "V" };
        var emptyList = new TaskList { Name = "空", SortKey = "W" };
        await lists.UpsertAsync(keptList, Ct);
        await lists.UpsertAsync(emptyList, Ct);
        var live = new TaskItem { ListId = keptList.Id, Title = "残る", SortKey = "V" };
        var deleted = new TaskItem { ListId = keptList.Id, Title = "消える", SortKey = "W" };
        await items.UpsertAsync(live, Ct);
        await items.UpsertAsync(deleted, Ct);
        await steps.UpsertAsync(new TaskStep { TaskId = deleted.Id, Title = "1", SortKey = "V" }, Ct);
        await items.SoftDeleteAsync(deleted.Id, Ct);
        await lists.SoftDeleteAsync(emptyList.Id, Ct);

        // keptList は論理削除していないので消さない。live も論理削除していないので消さない
        await sync.PurgeAsync([keptList.Id, emptyList.Id], [live.Id, deleted.Id], Ct);

        var snapshot = await sync.ReadAllAsync(Ct);
        snapshot.Lists.Select(l => l.Id).ShouldBe([keptList.Id]);
        snapshot.Tasks.Select(r => r.Task.Id).ShouldBe([live.Id]);
        await using var context = db.CreateDbContext();
        (await context.Steps.IgnoreQueryFilters().AnyAsync(s => s.TaskId == deleted.Id, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Purge_削除の記録のタスクがまだ属しているリストは消さない()
    {
        var list = new TaskList { Name = "L", SortKey = "V" };
        await lists.UpsertAsync(list, Ct);
        var task = new TaskItem { ListId = list.Id, Title = "A", SortKey = "V" };
        await items.UpsertAsync(task, Ct);
        await lists.SoftDeleteAsync(list.Id, Ct);

        await sync.PurgeAsync([list.Id], [], Ct);

        var snapshot = await sync.ReadAllAsync(Ct);
        snapshot.Lists.Select(l => l.Id).ShouldBe([list.Id]);
        snapshot.Tasks.Select(r => r.Task.Id).ShouldBe([task.Id]);
    }

    /// <summary>ほかの端末から、リストとタスクを 1 つずつ受け取る。</summary>
    private async Task<(TaskList List, TaskItem Task)> ApplyRemoteListAndTaskAsync()
    {
        var list = Remote(new TaskList { Name = "L", SortKey = "V" }, RemoteUpdated);
        var task = Remote(new TaskItem { ListId = list.Id, Title = "A", SortKey = "V" }, RemoteUpdated);
        await sync.ApplyAsync([list], [new SyncTaskRecord(task, [])], Ct);
        return (await lists.GetAsync(list.Id, Ct) ?? throw new InvalidOperationException(),
            await items.GetAsync(task.Id, Ct) ?? throw new InvalidOperationException());
    }

    private static T Remote<T>(T entity, DateTimeOffset updatedAt)
        where T : SyncEntity
    {
        entity.CreatedAt = RemoteCreated;
        entity.UpdatedAt = updatedAt;
        entity.UpdatedBy = OtherDevice;
        return entity;
    }

    [Fact]
    public async Task Apply_ステップのIDがほかのタスクのものとぶつかったら_そのステップだけを取り込まない()
    {
        var list = new TaskList { Name = "リスト", SortKey = "V" };
        await lists.UpsertAsync(list, Ct);
        var other = new TaskItem { ListId = list.Id, Title = "ほかのタスク", SortKey = "V" };
        await items.UpsertAsync(other, Ct);
        var used = new TaskStep { TaskId = other.Id, Title = "もとのステップ", SortKey = "V" };
        await steps.UpsertAsync(used, Ct);

        var received = new TaskItem { ListId = list.Id, Title = "受け取ったタスク", SortKey = "W" };
        var added = new TaskStep { Id = Guid.NewGuid(), Title = "足す", SortKey = "V" };
        await sync.ApplyAsync(
            [], [new SyncTaskRecord(received, [new TaskStep { Id = used.Id, Title = "ぶつかる", SortKey = "U" }, added])], Ct);

        (await steps.GetByTaskAsync(received.Id, Ct)).Select(s => s.Id).ShouldBe([added.Id]);
        (await steps.GetByTaskAsync(other.Id, Ct)).Single().Title.ShouldBe("もとのステップ");
    }

    [Fact]
    public async Task 受け取るタスクとステップの件数が_SQLのパラメーターの上限を超えても取り込める()
    {
        // SQLite の上限は 32,766
        const int count = 33_000;
        var list = new TaskList { Name = "リスト", SortKey = "V" };
        var received = new SyncTaskRecord(
            new TaskItem { ListId = list.Id, Title = "ステップの多いタスク", SortKey = "V" },
            Enumerable.Range(0, count).Select(i => new TaskStep { Id = Guid.NewGuid(), Title = $"ステップ {i}", SortKey = "V" }).ToList());

        await sync.ApplyAsync([list], [received], Ct);
        (await steps.GetByTaskAsync(received.Task.Id, Ct)).Count.ShouldBe(count);

        // タスクの ID の一覧が長いときも同じ
        var deleted = new TaskItem { ListId = list.Id, Title = "削除したタスク", SortKey = "W", IsDeleted = true };
        await sync.ApplyAsync([], [new SyncTaskRecord(deleted, [])], Ct);
        await sync.PurgeAsync([], [deleted.Id, .. Enumerable.Range(0, count).Select(_ => Guid.NewGuid())], Ct);
        (await sync.ReadAllAsync(Ct)).Tasks.Select(r => r.Task.Id).ShouldBe([received.Task.Id]);
    }
}
