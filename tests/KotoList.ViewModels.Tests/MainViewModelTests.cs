using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

public class MainViewModelTests
{
    private readonly ITaskListRepository lists = Substitute.For<ITaskListRepository>();
    private readonly ITaskItemRepository items = Substitute.For<ITaskItemRepository>();
    private readonly ITaskStepRepository steps = Substitute.For<ITaskStepRepository>();
    private readonly IClock clock = Substitute.For<IClock>();
    private readonly TaskList defaultList = new() { Name = "タスク", IsDefault = true, SortKey = "V" };
    private readonly TaskList workList = new() { Name = "仕事", SortKey = "W" };
    private readonly MainViewModel viewModel;

    public MainViewModelTests()
    {
        clock.Today.Returns(new DateOnly(2026, 12, 10));
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero));
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([defaultList, workList]);
        items.GetByListAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        items.GetSmartListAsync(Arg.Any<SmartListKind>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        items.SearchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([]);

        var taskService = new TaskService(lists, items, steps, Substitute.For<IReminderScheduler>(), clock);
        viewModel = new MainViewModel(lists, items, steps, taskService, clock);
    }

    [Fact]
    public async Task Initialize_リストを読み込み_今日の予定を表示する()
    {
        await viewModel.InitializeAsync("タスク");

        viewModel.SmartLists.Count.ShouldBe(5);
        viewModel.Lists.Select(l => l.Name).ShouldBe(["タスク", "仕事"]);
        viewModel.SelectedNavItem.ShouldBe(viewModel.SmartLists[0]);
        viewModel.SelectedNavItem!.SmartList.ShouldBe(SmartListKind.MyDay);
        await items.Received().GetSmartListAsync(SmartListKind.MyDay, clock.Today, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reload_未完了と完了済みに分ける()
    {
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(
        [
            new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V" },
            new TaskItem { ListId = workList.Id, Title = "B", SortKey = "W", IsCompleted = true },
        ]);
        await viewModel.InitializeAsync("タスク");

        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["A"]);
        viewModel.CompletedTasks.Select(t => t.Title).ShouldBe(["B"]);
        viewModel.CompletedCount.ShouldBe(1);
    }

    [Fact]
    public async Task AddTask_今日の予定では既定のリストに入れて今日の予定に追加する()
    {
        await viewModel.InitializeAsync("タスク");
        viewModel.NewTaskTitle = "牛乳を買う";

        await viewModel.AddTaskCommand.ExecuteAsync(null);

        await items.Received(1).UpsertAsync(
            Arg.Is<TaskItem>(t => t.ListId == defaultList.Id && t.Title == "牛乳を買う" && t.MyDayDate == clock.Today),
            Arg.Any<CancellationToken>());
        viewModel.NewTaskTitle.ShouldBe("");
        viewModel.ActiveTasks.First().Title.ShouldBe("牛乳を買う");
    }

    [Fact]
    public async Task AddTask_完了済みのスマートリストでは追加できない()
    {
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.SmartLists.Single(s => s.SmartList == SmartListKind.Completed);
        viewModel.NewTaskTitle = "A";

        viewModel.CanAddTask.ShouldBeFalse();
        viewModel.AddTaskCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Search_検索中は選択中のリストを外し_空で検索をやめる()
    {
        await viewModel.InitializeAsync("タスク");

        await viewModel.SearchCommand.ExecuteAsync("牛乳");
        viewModel.IsSearching.ShouldBeTrue();
        viewModel.SelectedNavItem.ShouldBeNull();
        await items.Received(1).SearchAsync("牛乳", Arg.Any<CancellationToken>());

        await viewModel.SearchCommand.ExecuteAsync("");
        viewModel.IsSearching.ShouldBeFalse();
        viewModel.SelectedNavItem.ShouldBe(viewModel.SmartLists[0]);
    }
}
