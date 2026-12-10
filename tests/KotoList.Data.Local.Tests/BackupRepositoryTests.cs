using KotoList.Core.Models;
using KotoList.Data.Local.Repositories;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Tests;

public sealed class BackupRepositoryTests : IAsyncLifetime
{
    private readonly TestClock clock = new();
    private TestDatabase db = null!;
    private TaskListRepository lists = null!;
    private TaskItemRepository items = null!;
    private TaskStepRepository steps = null!;
    private BackupRepository backup = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        db = await TestDatabase.CreateAsync(clock);
        lists = new TaskListRepository(db, clock);
        items = new TaskItemRepository(db, clock);
        steps = new TaskStepRepository(db, clock);
        backup = new BackupRepository(db, clock);
    }

    public ValueTask DisposeAsync() => db.DisposeAsync();

    [Fact]
    public async Task ReadAll_論理削除したものは含めない()
    {
        var list = new TaskList { Name = "リスト", SortKey = "V" };
        await lists.UpsertAsync(list, Ct);
        var kept = new TaskItem { ListId = list.Id, Title = "残す", SortKey = "V" };
        var deleted = new TaskItem { ListId = list.Id, Title = "消す", SortKey = "W" };
        await items.UpsertAsync(kept, Ct);
        await items.UpsertAsync(deleted, Ct);
        await steps.UpsertAsync(new TaskStep { TaskId = kept.Id, Title = "ステップ", SortKey = "V" }, Ct);
        await items.SoftDeleteAsync(deleted.Id, Ct);

        var snapshot = await backup.ReadAllAsync(Ct);

        snapshot.Lists.Select(l => l.Id).ShouldBe([list.Id]);
        snapshot.Tasks.Select(t => t.Id).ShouldBe([kept.Id]);
        snapshot.Steps.Single().TaskId.ShouldBe(kept.Id);
    }

    [Fact]
    public async Task ReplaceAll_今のデータを論理削除し_同じIDのものは復活させる()
    {
        // 今のデータ
        var current = new TaskList { Name = "今のリスト", SortKey = "V", IsDefault = true };
        await lists.UpsertAsync(current, Ct);
        var revived = new TaskItem { ListId = current.Id, Title = "古い名前", SortKey = "V" };
        await items.UpsertAsync(revived, Ct);
        await items.SoftDeleteAsync(revived.Id, Ct);
        var removed = new TaskItem { ListId = current.Id, Title = "バックアップに無い", SortKey = "W" };
        await items.UpsertAsync(removed, Ct);

        // バックアップのデータ（revived と同じ ID のタスクを含む）
        clock.UtcNow = clock.UtcNow.AddHours(1);
        var createdAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var restoredList = new TaskList { Name = "復元したリスト", SortKey = "V", IsDefault = true, CreatedAt = createdAt };
        var restoredTask = new TaskItem { Id = revived.Id, ListId = restoredList.Id, Title = "新しい名前", SortKey = "V", CreatedAt = createdAt };
        var restoredStep = new TaskStep { TaskId = restoredTask.Id, Title = "ステップ", SortKey = "V", CreatedAt = createdAt };

        await backup.ReplaceAllAsync(new BackupSnapshot([restoredList], [restoredTask], [restoredStep]), Ct);

        var snapshot = await backup.ReadAllAsync(Ct);
        snapshot.Lists.Select(l => l.Name).ShouldBe(["復元したリスト"]);
        snapshot.Tasks.Single().Title.ShouldBe("新しい名前");
        snapshot.Tasks.Single().ListId.ShouldBe(restoredList.Id);
        snapshot.Tasks.Single().CreatedAt.ShouldBe(createdAt);
        snapshot.Tasks.Single().UpdatedAt.ShouldBe(clock.UtcNow);
        snapshot.Steps.Single().Title.ShouldBe("ステップ");

        // 置き換えたデータは論理削除として残る（同期で削除を伝えるため）
        await using var context = db.CreateDbContext();
        var old = await context.Tasks.IgnoreQueryFilters().SingleAsync(t => t.Id == removed.Id, Ct);
        old.IsDeleted.ShouldBeTrue();
        old.DeletedAt.ShouldBe(clock.UtcNow);
        (await context.Lists.IgnoreQueryFilters().SingleAsync(l => l.Id == current.Id, Ct)).IsDeleted.ShouldBeTrue();
    }

    [Fact]
    public async Task ReplaceAll_失敗したら何も変えない()
    {
        var current = new TaskList { Name = "今のリスト", SortKey = "V" };
        await lists.UpsertAsync(current, Ct);

        // リストの無いタスク（外部キー違反）で失敗させる
        var broken = new TaskItem { ListId = Guid.NewGuid(), Title = "A", SortKey = "V" };
        await Should.ThrowAsync<DbUpdateException>(
            () => backup.ReplaceAllAsync(new BackupSnapshot([], [broken], []), Ct));

        (await backup.ReadAllAsync(Ct)).Lists.Select(l => l.Id).ShouldBe([current.Id]);
    }
}
