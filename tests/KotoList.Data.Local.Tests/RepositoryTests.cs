using KotoList.Core.Models;
using KotoList.Data.Local.Repositories;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Tests;

public sealed class RepositoryTests : IAsyncLifetime
{
    private readonly TestClock clock = new();
    private TestDatabase db = null!;
    private TaskListRepository lists = null!;
    private TaskItemRepository items = null!;
    private TaskStepRepository steps = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        db = await TestDatabase.CreateAsync(clock);
        lists = new TaskListRepository(db, clock);
        items = new TaskItemRepository(db, clock);
        steps = new TaskStepRepository(db, clock);
    }

    public ValueTask DisposeAsync() => db.DisposeAsync();

    [Fact]
    public async Task Upsert_追加すると作成日時と更新日時が入り_更新すると更新日時だけ変わる()
    {
        var list = new TaskList { Name = "仕事", SortKey = "V" };
        await lists.UpsertAsync(list, Ct);

        var created = await lists.GetAsync(list.Id, Ct);
        created.ShouldNotBeNull();
        created.CreatedAt.ShouldBe(clock.UtcNow);
        created.UpdatedAt.ShouldBe(clock.UtcNow);

        var createdAt = clock.UtcNow;
        clock.UtcNow = createdAt.AddMinutes(5);
        created.Name = "仕事（新）";
        await lists.UpsertAsync(created, Ct);

        var updated = await lists.GetAsync(list.Id, Ct);
        updated.ShouldNotBeNull();
        updated.Name.ShouldBe("仕事（新）");
        updated.CreatedAt.ShouldBe(createdAt);
        updated.UpdatedAt.ShouldBe(clock.UtcNow);
    }

    [Fact]
    public async Task Upsert_繰り返しを保存でき_nullに戻せる()
    {
        var list = await AddListAsync();
        var item = new TaskItem
        {
            ListId = list.Id,
            Title = "A",
            SortKey = "V",
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Weekly, 2, DaysOfWeek.Monday | DaysOfWeek.Friday),
        };
        await items.UpsertAsync(item, Ct);

        var loaded = await items.GetAsync(item.Id, Ct);
        loaded.ShouldNotBeNull();
        loaded.Recurrence.ShouldBe(item.Recurrence);

        loaded.Recurrence = null;
        await items.UpsertAsync(loaded, Ct);
        (await items.GetAsync(item.Id, Ct))!.Recurrence.ShouldBeNull();
    }

    [Fact]
    public async Task GetByList_並び順は序数比較()
    {
        var list = await AddListAsync();
        foreach (var key in new[] { "b", "B", "a", "1" })
        {
            await items.UpsertAsync(new TaskItem { ListId = list.Id, Title = key, SortKey = key }, Ct);
        }

        var result = await items.GetByListAsync(list.Id, Ct);

        result.Select(t => t.SortKey).ShouldBe(["1", "B", "a", "b"]);
    }

    [Fact]
    public async Task SoftDelete_タスクとステップが見えなくなるが_レコードは残る()
    {
        var list = await AddListAsync();
        var item = new TaskItem { ListId = list.Id, Title = "A", SortKey = "V" };
        await items.UpsertAsync(item, Ct);
        await steps.UpsertAsync(new TaskStep { TaskId = item.Id, Title = "S", SortKey = "V" }, Ct);

        clock.UtcNow = clock.UtcNow.AddHours(1);
        await items.SoftDeleteAsync(item.Id, Ct);

        (await items.GetAsync(item.Id, Ct)).ShouldBeNull();
        (await items.GetByListAsync(list.Id, Ct)).ShouldBeEmpty();
        (await steps.GetByTaskAsync(item.Id, Ct)).ShouldBeEmpty();

        // 同期のため、論理削除したレコードは削除日時付きで残る
        await using var context = db.CreateDbContext();
        var raw = await context.Tasks.IgnoreQueryFilters().SingleAsync(t => t.Id == item.Id, Ct);
        raw.IsDeleted.ShouldBeTrue();
        raw.DeletedAt.ShouldBe(clock.UtcNow);
        raw.UpdatedAt.ShouldBe(clock.UtcNow);
        (await context.Steps.IgnoreQueryFilters().CountAsync(s => s.TaskId == item.Id && s.IsDeleted, Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task SoftDelete_リストを消すと配下のタスクも消える()
    {
        var list = await AddListAsync();
        var item = new TaskItem { ListId = list.Id, Title = "A", SortKey = "V", IsImportant = true };
        await items.UpsertAsync(item, Ct);

        await lists.SoftDeleteAsync(list.Id, Ct);

        (await lists.GetAllAsync(Ct)).ShouldBeEmpty();
        (await items.GetSmartListAsync(SmartListKind.Important, clock.Today, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task GetSmartList_完了済みは完了日時の新しい順()
    {
        var list = await AddListAsync();
        var older = new TaskItem { ListId = list.Id, Title = "old", SortKey = "V", IsCompleted = true, CompletedAt = clock.UtcNow.AddDays(-1) };
        var newer = new TaskItem { ListId = list.Id, Title = "new", SortKey = "W", IsCompleted = true, CompletedAt = clock.UtcNow };
        var active = new TaskItem { ListId = list.Id, Title = "active", SortKey = "X" };
        await items.UpsertAsync(older, Ct);
        await items.UpsertAsync(newer, Ct);
        await items.UpsertAsync(active, Ct);

        var result = await items.GetSmartListAsync(SmartListKind.Completed, clock.Today, Ct);

        result.Select(t => t.Title).ShouldBe(["new", "old"]);
    }

    [Fact]
    public async Task その場に残しているタスクは_すべてと重要に出て_片付けるときに読める()
    {
        var list = await AddListAsync();
        var staying = new TaskItem { ListId = list.Id, Title = "staying", SortKey = "V", IsImportant = true, IsCompleted = true, CompletedAt = clock.UtcNow, StaysInPlace = true };
        var done = new TaskItem { ListId = list.Id, Title = "done", SortKey = "W", IsImportant = true, IsCompleted = true, CompletedAt = clock.UtcNow };
        var active = new TaskItem { ListId = list.Id, Title = "active", SortKey = "X", IsImportant = true };
        var deleted = new TaskItem { ListId = list.Id, Title = "deleted", SortKey = "Y", IsCompleted = true, StaysInPlace = true };
        foreach (var item in new[] { staying, done, active, deleted })
        {
            await items.UpsertAsync(item, Ct);
        }

        await items.SoftDeleteAsync(deleted.Id, Ct);

        (await items.GetSmartListAsync(SmartListKind.All, clock.Today, Ct)).Select(t => t.Title).ShouldBe(["staying", "active"]);
        (await items.GetSmartListAsync(SmartListKind.Important, clock.Today, Ct)).Select(t => t.Title).ShouldBe(["staying", "active"]);
        (await items.GetSmartListAsync(SmartListKind.Completed, clock.Today, Ct)).Select(t => t.Title).ShouldBe(["staying", "done"], ignoreOrder: true);
        (await items.GetStayingInPlaceAsync(Ct)).ShouldHaveSingleItem().Title.ShouldBe("staying");
    }

    [Fact]
    public async Task GetSmartList_今日の予定は今日追加したものだけ()
    {
        var list = await AddListAsync();
        await items.UpsertAsync(new TaskItem { ListId = list.Id, Title = "today", SortKey = "V", MyDayDate = clock.Today }, Ct);
        await items.UpsertAsync(new TaskItem { ListId = list.Id, Title = "yesterday", SortKey = "W", MyDayDate = clock.Today.AddDays(-1) }, Ct);

        var result = await items.GetSmartListAsync(SmartListKind.MyDay, clock.Today, Ct);

        result.Select(t => t.Title).ShouldBe(["today"]);
    }

    [Fact]
    public async Task Search_タイトル_メモ_ステップを対象にする()
    {
        var list = await AddListAsync();
        var byTitle = new TaskItem { ListId = list.Id, Title = "牛乳を買う", SortKey = "V" };
        var byNote = new TaskItem { ListId = list.Id, Title = "買い物", Note = "牛乳とパン", SortKey = "W" };
        var byStep = new TaskItem { ListId = list.Id, Title = "週末の準備", SortKey = "X" };
        var other = new TaskItem { ListId = list.Id, Title = "掃除", SortKey = "Y" };
        foreach (var item in new[] { byTitle, byNote, byStep, other })
        {
            await items.UpsertAsync(item, Ct);
        }

        await steps.UpsertAsync(new TaskStep { TaskId = byStep.Id, Title = "牛乳", SortKey = "V" }, Ct);

        var result = await items.SearchAsync("牛乳", Ct);

        result.Select(t => t.Id).ShouldBe([byTitle.Id, byNote.Id, byStep.Id], ignoreOrder: true);
    }

    private async Task<TaskList> AddListAsync()
    {
        var list = new TaskList { Name = "リスト", SortKey = "V" };
        await lists.UpsertAsync(list, Ct);
        return list;
    }

    [Theory]
    [InlineData("milk")]
    [InlineData("MILK")]
    public async Task Search_半角の英字の大文字と小文字を区別しない(string keyword)
    {
        var list = await AddListAsync();
        var byTitle = new TaskItem { ListId = list.Id, Title = "Buy Milk", SortKey = "V" };
        var byNote = new TaskItem { ListId = list.Id, Title = "A", Note = "milk and bread", SortKey = "W" };
        var byStep = new TaskItem { ListId = list.Id, Title = "B", SortKey = "X" };
        foreach (var item in new[] { byTitle, byNote, byStep })
        {
            await items.UpsertAsync(item, Ct);
        }

        await steps.UpsertAsync(new TaskStep { TaskId = byStep.Id, Title = "Get MILK", SortKey = "V" }, Ct);

        (await items.SearchAsync(keyword, Ct)).Select(t => t.Id).ShouldBe([byTitle.Id, byNote.Id, byStep.Id], ignoreOrder: true);
    }

    [Theory]
    [InlineData("50%", "50% 引き")]
    [InlineData("a_b", "a_b")]
    [InlineData(@"c:\d", @"C:\D を開く")]
    public async Task Search_LIKEの記号も文字どおりに探す(string keyword, string expected)
    {
        var list = await AddListAsync();
        foreach (var title in new[] { "50% 引き", "500 円", "a_b", "axb", @"C:\D を開く", "C:D" })
        {
            await items.UpsertAsync(new TaskItem { ListId = list.Id, Title = title, SortKey = "V" }, Ct);
        }

        (await items.SearchAsync(keyword, Ct)).Select(t => t.Title).ShouldBe([expected]);
    }

    [Fact]
    public async Task Search_とても長い文字でもエラーにしない()
    {
        (await items.SearchAsync(new string('%', 5000), Ct)).ShouldBeEmpty();
        (await items.SearchAsync(new string('あ', 100_000), Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task SaveWithNextOccurrence_完了と次の回とステップを保存し_失敗したら何も変えない()
    {
        var list = await AddListAsync();
        var task = new TaskItem { ListId = list.Id, Title = "A", SortKey = "V" };
        await items.UpsertAsync(task, Ct);
        var step = new TaskStep { TaskId = task.Id, Title = "1", SortKey = "V" };
        await steps.UpsertAsync(step, Ct);
        var next = new TaskItem { ListId = list.Id, Title = "A", SortKey = "W" };

        // ステップの ID をぶつけて失敗させる
        task.IsCompleted = true;
        await Should.ThrowAsync<DbUpdateException>(() => items.SaveWithNextOccurrenceAsync(
            task, next, [new TaskStep { Id = step.Id, TaskId = next.Id, Title = "1", SortKey = "V" }], Ct));
        (await items.GetAsync(task.Id, Ct))!.IsCompleted.ShouldBeFalse();
        (await items.GetAsync(next.Id, Ct)).ShouldBeNull();

        await items.SaveWithNextOccurrenceAsync(
            task, next, [new TaskStep { TaskId = next.Id, Title = "1", SortKey = "V" }], Ct);
        (await items.GetAsync(task.Id, Ct))!.IsCompleted.ShouldBeTrue();
        (await items.GetAsync(next.Id, Ct)).ShouldNotBeNull();
        (await steps.GetByTaskAsync(next.Id, Ct)).Single().Title.ShouldBe("1");
    }
}
