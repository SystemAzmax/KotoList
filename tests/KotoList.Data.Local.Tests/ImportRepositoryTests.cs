using KotoList.Core.Import;
using KotoList.Core.Models;
using KotoList.Data.Local.Repositories;

namespace KotoList.Data.Local.Tests;

public sealed class ImportRepositoryTests : IAsyncLifetime
{
    private readonly TestClock clock = new();
    private TestDatabase db = null!;
    private TaskListRepository lists = null!;
    private TaskItemRepository items = null!;
    private TaskStepRepository steps = null!;
    private ImportRepository import = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        db = await TestDatabase.CreateAsync(clock);
        lists = new TaskListRepository(db, clock);
        items = new TaskItemRepository(db, clock);
        steps = new TaskStepRepository(db, clock);
        import = new ImportRepository(db, clock);
    }

    public ValueTask DisposeAsync() => db.DisposeAsync();

    [Fact]
    public async Task Save_リストとタスクとステップをまとめて保存し_取り込み元で探せる()
    {
        var list = new TaskList { Name = "仕事", SortKey = "V", Source = TaskSources.MicrosoftToDo, SourceId = "L1" };
        var task = new TaskItem { ListId = list.Id, Title = "A", SortKey = "V", Source = TaskSources.MicrosoftToDo, SourceId = "T1", CreatedAt = clock.UtcNow.AddDays(-10) };
        var step = new TaskStep { TaskId = task.Id, Title = "S", SortKey = "V" };

        await import.SaveAsync(new ImportBatch([list], [task], [step], []), Ct);

        (await import.GetListsBySourceAsync(TaskSources.MicrosoftToDo, Ct)).Single().SourceId.ShouldBe("L1");
        var saved = (await import.GetTasksBySourceAsync(TaskSources.MicrosoftToDo, Ct)).Single();
        saved.SourceId.ShouldBe("T1");
        saved.CreatedAt.ShouldBe(clock.UtcNow.AddDays(-10));
        (await steps.GetByTaskAsync(task.Id, Ct)).Single().Title.ShouldBe("S");
    }

    [Fact]
    public async Task Save_上書きしたタスクのステップは置き換える()
    {
        var list = new TaskList { Name = "仕事", SortKey = "V" };
        await lists.UpsertAsync(list, Ct);
        var task = new TaskItem { ListId = list.Id, Title = "古い", SortKey = "V", Source = TaskSources.MicrosoftToDo, SourceId = "T1" };
        await items.UpsertAsync(task, Ct);
        await steps.UpsertAsync(new TaskStep { TaskId = task.Id, Title = "古いステップ", SortKey = "V" }, Ct);

        task.Title = "新しい";
        await import.SaveAsync(
            new ImportBatch([], [task], [new TaskStep { TaskId = task.Id, Title = "新しいステップ", SortKey = "V" }], [task.Id]),
            Ct);

        (await items.GetAsync(task.Id, Ct))!.Title.ShouldBe("新しい");
        (await steps.GetByTaskAsync(task.Id, Ct)).Select(s => s.Title).ShouldBe(["新しいステップ"]);
    }

    [Fact]
    public async Task GetBySource_取り込み元の違うものと論理削除したものは返さない()
    {
        var list = new TaskList { Name = "仕事", SortKey = "V" };
        await lists.UpsertAsync(list, Ct);
        var kept = new TaskItem { ListId = list.Id, Title = "A", SortKey = "V", Source = TaskSources.MicrosoftToDo, SourceId = "T1" };
        var deleted = new TaskItem { ListId = list.Id, Title = "B", SortKey = "W", Source = TaskSources.MicrosoftToDo, SourceId = "T2" };
        var own = new TaskItem { ListId = list.Id, Title = "C", SortKey = "X" };
        foreach (var t in new[] { kept, deleted, own })
        {
            await items.UpsertAsync(t, Ct);
        }

        await items.SoftDeleteAsync(deleted.Id, Ct);

        (await import.GetTasksBySourceAsync(TaskSources.MicrosoftToDo, Ct)).Select(t => t.Id).ShouldBe([kept.Id]);
    }
}
