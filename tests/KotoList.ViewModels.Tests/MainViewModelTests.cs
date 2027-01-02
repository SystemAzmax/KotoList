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
    private readonly IAppSettings settings = Substitute.For<IAppSettings>();
    private readonly ISoundEffects sounds = Substitute.For<ISoundEffects>();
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
        viewModel = new MainViewModel(lists, items, steps, taskService, settings, sounds, clock);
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

    [Theory]
    [InlineData("Important")]
    [InlineData("Completed")]
    public async Task Initialize_設定のスマートリストを表示する(string key)
    {
        settings.StartupListKey.Returns(key);

        await viewModel.InitializeAsync("タスク");

        viewModel.SelectedNavItem!.Key.ShouldBe(key);
    }

    [Fact]
    public async Task Initialize_設定のユーザーのリストを表示する()
    {
        settings.StartupListKey.Returns(workList.Id.ToString("D"));

        await viewModel.InitializeAsync("タスク");

        viewModel.SelectedNavItem!.List.ShouldBe(workList);
        await items.Received().GetByListAsync(workList.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Initialize_設定のリストが削除されていたら今日の予定を表示する()
    {
        settings.StartupListKey.Returns(Guid.NewGuid().ToString("D"));

        await viewModel.InitializeAsync("タスク");

        viewModel.SelectedNavItem.ShouldBe(viewModel.SmartLists[0]);
    }

    [Fact]
    public async Task Initialize_もう一度呼ぶと_リストと一覧を読み込み直す()
    {
        await viewModel.InitializeAsync("タスク");
        var task = new TaskItem { ListId = defaultList.Id, Title = "復元したタスク", SortKey = "V", MyDayDate = clock.Today };
        var restoredList = new TaskList { Name = "復元したリスト", IsDefault = true, SortKey = "V" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([restoredList]);
        items.GetSmartListAsync(SmartListKind.MyDay, clock.Today, Arg.Any<CancellationToken>()).Returns([task]);

        await viewModel.InitializeAsync("タスク");

        viewModel.Lists.Select(l => l.Name).ShouldBe(["復元したリスト"]);
        viewModel.SelectedNavItem.ShouldBe(viewModel.SmartLists[0]);
        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["復元したタスク"]);
    }

    [Fact]
    public async Task CloseDetail_保存していないメモを保存してから閉じる()
    {
        var task = new TaskItem { ListId = defaultList.Id, Title = "報告書", SortKey = "V" };
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);
        items.GetByListAsync(defaultList.Id, Arg.Any<CancellationToken>()).Returns([task]);
        await viewModel.InitializeAsync("タスク");
        await viewModel.ShowTaskAsync(task.Id);
        viewModel.Detail!.Note = "メモ";

        await viewModel.CloseDetailAsync();

        viewModel.SelectedTask.ShouldBeNull();
        viewModel.Detail.ShouldBeNull();
        task.Note.ShouldBe("メモ");
        await items.Received().UpsertAsync(task, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ShowTask_タスクのリストを選んで詳細を表示する()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "報告書", SortKey = "V" };
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns([task]);
        await viewModel.InitializeAsync("タスク");

        var shown = await viewModel.ShowTaskAsync(task.Id);

        shown.ShouldBeTrue();
        viewModel.SelectedNavItem!.List.ShouldBe(workList);
        viewModel.SelectedTask!.Id.ShouldBe(task.Id);
        viewModel.Detail!.TaskId.ShouldBe(task.Id);
    }

    [Fact]
    public async Task ShowTask_初期化が終わるまで待つ()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "報告書", SortKey = "V" };
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns([task]);

        var showing = viewModel.ShowTaskAsync(task.Id);
        showing.IsCompleted.ShouldBeFalse();
        await viewModel.InitializeAsync("タスク");

        (await showing).ShouldBeTrue();
        viewModel.SelectedTask!.Id.ShouldBe(task.Id);
    }

    [Fact]
    public async Task ShowTask_削除されたタスクなら何もしない()
    {
        await viewModel.InitializeAsync("タスク");

        var shown = await viewModel.ShowTaskAsync(Guid.NewGuid());

        shown.ShouldBeFalse();
        viewModel.SelectedNavItem.ShouldBe(viewModel.SmartLists[0]);
    }

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(false, false, 0)]
    [InlineData(true, true, 0)]
    public async Task ToggleCompleted_完了にしたときだけ_設定に従って効果音を鳴らす(bool soundEnabled, bool alreadyCompleted, int expectedPlays)
    {
        settings.PlayCompletionSound.Returns(soundEnabled);
        var item = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V", IsCompleted = alreadyCompleted };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        await viewModel.InitializeAsync("タスク");

        await viewModel.ToggleCompletedCommand.ExecuteAsync(new TaskItemViewModel(item, clock.Today));

        sounds.Received(expectedPlays).PlayTaskCompleted();
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task ToggleCompleted_設定と繰り返しに従って_その場に残すかすぐ移すかを決める(
        bool moveImmediately, bool recurring, bool staysInPlace)
    {
        settings.MoveCompletedTasksImmediately.Returns(moveImmediately);
        var item = new TaskItem
        {
            ListId = workList.Id,
            Title = "A",
            SortKey = "V",
            DueDate = clock.Today,
            Recurrence = recurring ? new RecurrenceRule(RecurrenceFrequency.Daily) : null,
        };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(_ => [item]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        await viewModel.ToggleCompletedCommand.ExecuteAsync(viewModel.ActiveTasks[0]);

        item.IsCompleted.ShouldBeTrue();
        item.StaysInPlace.ShouldBe(staysInPlace); // 同期でほかの端末にも伝えるため、データに記録する
        viewModel.ActiveTasks.Any(t => t.Id == item.Id).ShouldBe(staysInPlace);
        viewModel.CompletedTasks.Any(t => t.Id == item.Id).ShouldBe(!staysInPlace);
        viewModel.PendingCompletedCount.ShouldBe(staysInPlace ? 1 : 0);
    }

    [Fact]
    public async Task MovePendingCompletedTasks_その場に残したタスクを完了済みに移す()
    {
        var item = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(_ => [item]);
        ReturnStayingInPlace(item);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        await viewModel.ToggleCompletedCommand.ExecuteAsync(viewModel.ActiveTasks[0]);

        // ほかの操作で読み込み直しても、その場に残る
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.ActiveTasks.Select(t => t.Id).ShouldBe([item.Id]);

        await viewModel.MovePendingCompletedTasksCommand.ExecuteAsync(null);

        item.StaysInPlace.ShouldBeFalse();
        viewModel.ActiveTasks.ShouldBeEmpty();
        viewModel.CompletedTasks.Select(t => t.Id).ShouldBe([item.Id]);
        viewModel.PendingCompletedCount.ShouldBe(0);
    }

    [Fact]
    public async Task Reload_ほかの端末でその場に残したタスクも_その場に出す()
    {
        // 同期で受け取ったタスク（この端末ではチェックを入れていない）
        var received = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V", IsCompleted = true, StaysInPlace = true };
        var done = new TaskItem { ListId = workList.Id, Title = "B", SortKey = "W", IsCompleted = true };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(_ => [received, done]);
        await viewModel.InitializeAsync("タスク");

        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["A"]);
        viewModel.CompletedTasks.Select(t => t.Title).ShouldBe(["B"]);
        viewModel.PendingCompletedCount.ShouldBe(1);
    }

    /// <summary>その場に残しているタスクを返すようにする（「完了したタスクを片付ける」で読む）。</summary>
    private void ReturnStayingInPlace(params TaskItem[] tasks) =>
        items.GetStayingInPlaceAsync(Arg.Any<CancellationToken>())
            .Returns(_ => [.. tasks.Where(t => t.StaysInPlace)]);

    [Fact]
    public async Task ToggleCompleted_完了を読み込まないスマートリストでも_その場に残す()
    {
        var first = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V", IsImportant = true };
        var second = new TaskItem { ListId = workList.Id, Title = "B", SortKey = "W", IsImportant = true };
        items.GetAsync(first.Id, Arg.Any<CancellationToken>()).Returns(first);
        ReturnStayingInPlace(first, second);

        // 「重要」は、未完了のタスクと、その場に残しているタスクを返す
        items.GetSmartListAsync(SmartListKind.Important, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(_ => [.. new[] { first, second }.Where(t => !t.IsCompleted || t.StaysInPlace)]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.SmartLists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        await viewModel.ToggleCompletedCommand.ExecuteAsync(viewModel.ActiveTasks[0]);

        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["A", "B"]);
        viewModel.PendingCompletedCount.ShouldBe(1);

        await viewModel.MovePendingCompletedTasksCommand.ExecuteAsync(null);

        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["B"]);
        viewModel.PendingCompletedCount.ShouldBe(0);
    }

    /// <summary>「重要」を開き、未完了のタスクと、その場に残しているタスクだけを返すようにする。</summary>
    private async Task OpenImportantAsync(params TaskItem[] tasks)
    {
        foreach (var task in tasks)
        {
            items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);
        }

        items.GetSmartListAsync(SmartListKind.Important, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(_ => [.. tasks.Where(t => t.IsImportant && (!t.IsCompleted || t.StaysInPlace))]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.SmartLists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task ToggleCompleted_スマートリストで複数残すと_それぞれ元の位置に戻す()
    {
        TaskItem[] tasks = [.. "ABCD".Select((c, i) => new TaskItem { ListId = workList.Id, Title = c.ToString(), SortKey = "VWXY"[i].ToString(), IsImportant = true })];
        await OpenImportantAsync(tasks);

        await viewModel.ToggleCompletedCommand.ExecuteAsync(viewModel.ActiveTasks[1]);
        await viewModel.ToggleCompletedCommand.ExecuteAsync(viewModel.ActiveTasks[3]);

        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["A", "B", "C", "D"]);
        viewModel.PendingCompletedCount.ShouldBe(2);
    }

    [Fact]
    public async Task ToggleImportant_残しているタスクの重要を外すと_重要の一覧から消す()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V", IsImportant = true };
        await OpenImportantAsync(task);
        await viewModel.ToggleCompletedCommand.ExecuteAsync(viewModel.ActiveTasks[0]);

        await viewModel.ToggleImportantCommand.ExecuteAsync(viewModel.ActiveTasks[0]);

        task.IsImportant.ShouldBeFalse();
        viewModel.ActiveTasks.ShouldBeEmpty();
        viewModel.PendingCompletedCount.ShouldBe(0);
    }

    [Fact]
    public async Task ToggleCompleted_別の一覧を開いて戻っても_その場に残っている()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V", IsImportant = true };
        var other = new TaskItem { ListId = workList.Id, Title = "B", SortKey = "W" };
        await OpenImportantAsync(task);
        await viewModel.ToggleCompletedCommand.ExecuteAsync(viewModel.ActiveTasks[0]);

        // リストを開いても、その場に残っている
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(_ => [task, other]);
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["A", "B"]);
        viewModel.PendingCompletedCount.ShouldBe(1);

        // リストの読み込みを止めておき、終わる前に「重要」へ戻る
        var listLoading = new TaskCompletionSource<IReadOnlyList<TaskItem>>();
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(listLoading.Task);
        viewModel.SelectedNavItem = viewModel.SmartLists[0];
        viewModel.SelectedNavItem = viewModel.Lists[1];
        var staleLoad = viewModel.ReloadTasksCommand.ExecutionTask.ShouldNotBeNull();
        staleLoad.IsCompleted.ShouldBeFalse();

        viewModel.SelectedNavItem = viewModel.SmartLists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["A"]);

        // 遅れて終わったリストの読み込みの結果は捨てる
        listLoading.SetResult([task, other]);
        await staleLoad;
        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["A"]);
    }

    [Fact]
    public async Task ToggleCompleted_完了済みのスマートリストでは_残さない()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V", IsCompleted = true, CompletedAt = DateTimeOffset.UnixEpoch };
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);
        items.GetSmartListAsync(SmartListKind.Completed, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(_ => [.. new[] { task }.Where(t => t.IsCompleted)]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.SmartLists.Single(s => s.SmartList == SmartListKind.Completed);
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        // 未完了に戻してから、もう一度完了にする
        await viewModel.ToggleCompletedCommand.ExecuteAsync(viewModel.CompletedTasks[0]);
        task.IsCompleted.ShouldBeFalse();
        viewModel.CompletedTasks.ShouldBeEmpty();

        // その場に残しているタスクも、完了済みの側に出す
        task.IsCompleted = true;
        task.StaysInPlace = true;
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        viewModel.ActiveTasks.ShouldBeEmpty();
        viewModel.CompletedTasks.Select(t => t.Id).ShouldBe([task.Id]);
    }

    [Fact]
    public async Task AddTask_計画済みでは_期限の順の位置に出して_そこまでスクロールする()
    {
        var later = new TaskItem { ListId = defaultList.Id, Title = "後", SortKey = "A", DueDate = clock.Today.AddDays(3) };
        List<TaskItem> saved = [later];
        await items.UpsertAsync(Arg.Do<TaskItem>(saved.Add), Arg.Any<CancellationToken>());
        items.GetSmartListAsync(SmartListKind.Planned, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(_ => [.. saved.OrderBy(t => t.DueDate)]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.SmartLists.Single(s => s.SmartList == SmartListKind.Planned);
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        TaskItemViewModel? scrolled = null;
        viewModel.TaskAdded += (_, task) => scrolled = task;
        viewModel.NewTaskTitle = "今日";

        await viewModel.AddTaskCommand.ExecuteAsync(null);

        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["今日", "後"]);
        scrolled.ShouldBe(viewModel.ActiveTasks[0]);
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
        // スマートリストでは追加したあとに読み込み直すので、保存したタスクを返す
        List<TaskItem> saved = [];
        await items.UpsertAsync(Arg.Do<TaskItem>(saved.Add), Arg.Any<CancellationToken>());
        items.GetSmartListAsync(SmartListKind.MyDay, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(_ => [.. saved]);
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

    [Fact]
    public async Task RenameList_前後の空白を除いた名前で保存し_表示名も変える()
    {
        lists.GetAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(new TaskList { Id = workList.Id, Name = "仕事", SortKey = "W" });
        await viewModel.InitializeAsync("タスク");
        var nav = viewModel.Lists[1];

        var renamed = await viewModel.RenameListAsync(nav, "  仕事（急ぎ）  ");

        renamed.ShouldBeTrue();
        nav.Name.ShouldBe("仕事（急ぎ）");
        nav.List!.Name.ShouldBe("仕事（急ぎ）");
        await lists.Received(1).UpsertAsync(Arg.Is<TaskList>(l => l.Id == workList.Id && l.Name == "仕事（急ぎ）"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RenameList_既定のリストも名前を変えられる()
    {
        lists.GetAsync(defaultList.Id, Arg.Any<CancellationToken>()).Returns(defaultList);
        await viewModel.InitializeAsync("タスク");

        var renamed = await viewModel.RenameListAsync(viewModel.Lists[0], "受信箱");

        renamed.ShouldBeTrue();
        viewModel.Lists[0].Name.ShouldBe("受信箱");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("仕事")]
    [InlineData(" 仕事 ")]
    public async Task RenameList_空か今と同じ名前なら何もしない(string? name)
    {
        await viewModel.InitializeAsync("タスク");
        var nav = viewModel.Lists[1];

        var renamed = await viewModel.RenameListAsync(nav, name);

        renamed.ShouldBeFalse();
        nav.Name.ShouldBe("仕事");
        await lists.DidNotReceive().UpsertAsync(Arg.Any<TaskList>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RenameList_スマートリストは名前を変えない()
    {
        await viewModel.InitializeAsync("タスク");

        var renamed = await viewModel.RenameListAsync(viewModel.SmartLists[0], "今日");

        renamed.ShouldBeFalse();
        await lists.DidNotReceive().UpsertAsync(Arg.Any<TaskList>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveList_並びを変えて_動かしたリストのキーを保存する()
    {
        var thirdList = new TaskList { Name = "買い物", SortKey = "X" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([defaultList, workList, thirdList]);
        await viewModel.InitializeAsync("タスク");
        var third = viewModel.Lists[2];

        await viewModel.MoveListAsync(third, 0);

        viewModel.Lists.Select(l => l.Name).ShouldBe(["買い物", "タスク", "仕事"]);
        string.CompareOrdinal(third.List!.SortKey, defaultList.SortKey).ShouldBeLessThan(0);
        await lists.Received(1).UpsertAsync(Arg.Is<TaskList>(l => l.Id == thirdList.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveList_同じ位置なら何もしない()
    {
        await viewModel.InitializeAsync("タスク");

        await viewModel.MoveListAsync(viewModel.Lists[1], 1);

        viewModel.Lists.Select(l => l.Name).ShouldBe(["タスク", "仕事"]);
        await lists.DidNotReceive().UpsertAsync(Arg.Any<TaskList>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CanReorderTasks_ユーザーのリストのときだけ()
    {
        await viewModel.InitializeAsync("タスク");
        viewModel.CanReorderTasks.ShouldBeFalse();

        viewModel.SelectedNavItem = viewModel.Lists[1];
        viewModel.CanReorderTasks.ShouldBeTrue();

        await viewModel.SearchCommand.ExecuteAsync("牛乳");
        viewModel.CanReorderTasks.ShouldBeFalse();
    }

    [Fact]
    public async Task SaveTaskOrder_一覧の今の順番を保存する()
    {
        var a = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "B" };
        var b = new TaskItem { ListId = workList.Id, Title = "B", SortKey = "D" };
        var c = new TaskItem { ListId = workList.Id, Title = "C", SortKey = "F" };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns([a, b, c]);
        items.GetAsync(c.Id, Arg.Any<CancellationToken>()).Returns(c);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        // 一覧の部品が C を先頭へ動かしたあと
        var taskC = viewModel.ActiveTasks[2];
        viewModel.ActiveTasks.Move(2, 0);
        await viewModel.SaveTaskOrderAsync(taskC);

        string.CompareOrdinal(taskC.Model.SortKey, a.SortKey).ShouldBeLessThan(0);
        await items.Received(1).UpsertAsync(Arg.Is<TaskItem>(t => t.Id == c.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveTaskOrder_スマートリストでは保存しない()
    {
        var a = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "B" };
        items.GetSmartListAsync(SmartListKind.MyDay, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([a]);
        await viewModel.InitializeAsync("タスク");
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        await viewModel.SaveTaskOrderAsync(viewModel.ActiveTasks[0]);

        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetMoveTargets_今のリスト以外のユーザーのリスト()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V" };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns([task]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        var targets = viewModel.GetMoveTargets(viewModel.ActiveTasks[0]);

        targets.Select(t => t.Name).ShouldBe(["タスク"]);
    }

    [Fact]
    public async Task MoveTaskToList_移したら一覧から消え_詳細も閉じる()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V" };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>())
            .Returns(_ => task.ListId == workList.Id ? [task] : Array.Empty<TaskItem>());
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);
        lists.GetAsync(defaultList.Id, Arg.Any<CancellationToken>()).Returns(defaultList);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];

        var moved = await viewModel.MoveTaskToListAsync(viewModel.ActiveTasks[0], viewModel.Lists[0]);

        moved.ShouldBeTrue();
        task.ListId.ShouldBe(defaultList.Id);
        viewModel.ActiveTasks.ShouldBeEmpty();
        viewModel.SelectedTask.ShouldBeNull();
    }

    [Fact]
    public async Task MoveTaskToList_スマートリストや今のリストには移さない()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V" };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns([task]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        var item = viewModel.ActiveTasks[0];

        (await viewModel.MoveTaskToListAsync(item, viewModel.SmartLists[0])).ShouldBeFalse();
        (await viewModel.MoveTaskToListAsync(item, viewModel.Lists[1])).ShouldBeFalse();
        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteCompletedTasks_表示している完了済みだけを削除し_詳細も閉じる()
    {
        var open = new TaskItem { ListId = workList.Id, Title = "未完了", SortKey = "B" };
        var done1 = new TaskItem { ListId = workList.Id, Title = "完了1", SortKey = "C", IsCompleted = true };
        var done2 = new TaskItem { ListId = workList.Id, Title = "完了2", SortKey = "D", IsCompleted = true };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns([open, done1, done2]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.SelectedTask = viewModel.CompletedTasks[0];

        await viewModel.DeleteCompletedTasksCommand.ExecuteAsync(null);

        await items.Received(1).SoftDeleteAsync(done1.Id, Arg.Any<CancellationToken>());
        await items.Received(1).SoftDeleteAsync(done2.Id, Arg.Any<CancellationToken>());
        await items.DidNotReceive().SoftDeleteAsync(open.Id, Arg.Any<CancellationToken>());
        viewModel.SelectedTask.ShouldBeNull();
    }

    [Fact]
    public async Task DeleteCompletedTasks_完了済みが無ければ何もしない()
    {
        await viewModel.InitializeAsync("タスク");

        await viewModel.DeleteCompletedTasksCommand.ExecuteAsync(null);

        await items.DidNotReceive().SoftDeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    // ---- 同期で受け取った変更（同期の形式 3.10） ----

    [Fact]
    public async Task ReloadAfterSync_リストの増減と名前と並び順を反映し_選んでいるリストはそのまま()
    {
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        var selected = viewModel.SelectedNavItem;
        var received = new TaskList { Id = workList.Id, Name = "仕事（変えた）", SortKey = "A" };
        var added = new TaskList { Name = "買い物", SortKey = "Z" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([received, defaultList, added]);

        await viewModel.ReloadAfterSyncAsync();

        viewModel.Lists.Select(l => l.Name).ShouldBe(["仕事（変えた）", "タスク", "買い物"]);
        viewModel.SelectedNavItem.ShouldBeSameAs(selected);
        selected!.List!.SortKey.ShouldBe("A");
    }

    [Fact]
    public async Task ReloadAfterSync_選んでいるリストが無くなったら今日の予定にする()
    {
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([defaultList]);

        await viewModel.ReloadAfterSyncAsync();

        viewModel.Lists.ShouldHaveSingleItem().Name.ShouldBe("タスク");
        viewModel.SelectedNavItem.ShouldBe(viewModel.SmartLists[0]);
    }

    [Fact]
    public async Task ReloadAfterSync_既定のリストがまとめられたら_スマートリストで足すタスクは残ったほうに入る()
    {
        var kept = new TaskList { Name = "タスク", IsDefault = true, SortKey = "U" };
        await viewModel.InitializeAsync("タスク");
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([kept, workList]);
        await viewModel.ReloadAfterSyncAsync();

        viewModel.NewTaskTitle = "牛乳";
        await viewModel.AddTaskCommand.ExecuteAsync(null);

        await items.Received(1).UpsertAsync(Arg.Is<TaskItem>(t => t.ListId == kept.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReloadAfterSync_詳細ペインのタイトルとメモのうち_編集していないほうを受け取った内容にし_編集中のほうは残す()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "前のタイトル", Note = "前のメモ", SortKey = "V" };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(_ => [task]);
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(_ => task);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        var detail = viewModel.Detail!;

        task = new TaskItem { Id = task.Id, ListId = workList.Id, Title = "受け取ったタイトル", Note = "受け取ったメモ", SortKey = "V", UpdatedAt = Received(1) };
        await viewModel.ReloadAfterSyncAsync();

        viewModel.Detail.ShouldBeSameAs(detail);
        detail.Title.ShouldBe("受け取ったタイトル");
        detail.Note.ShouldBe("受け取ったメモ");
        detail.HasUnsavedChanges.ShouldBeFalse();

        detail.Note = "編集中";
        task = new TaskItem { Id = task.Id, ListId = workList.Id, Title = "また受け取った", Note = "また受け取ったメモ", SortKey = "V", UpdatedAt = Received(2) };
        await viewModel.ReloadAfterSyncAsync();

        detail.Note.ShouldBe("編集中");
        detail.Title.ShouldBe("また受け取った");
    }

    [Fact]
    public async Task ReloadAfterExternalChange_更新日時が同じでも詳細ペインを読み込み直し_編集中のメモは残す()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "前", SortKey = "V" };
        IReadOnlyList<TaskStep> stored = [];
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(_ => [task]);
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(_ => task);
        steps.GetByTaskAsync(task.Id, Arg.Any<CancellationToken>()).Returns(_ => stored);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        var detail = viewModel.Detail!;
        await detail.LoadStepsCommand.ExecuteAsync(null);
        detail.Note = "編集中";

        stored = [new TaskStep { TaskId = task.Id, Title = "AI が足したステップ", SortKey = "a" }];
        await viewModel.ReloadAfterExternalChangeAsync();

        detail.Steps.ShouldHaveSingleItem().Title.ShouldBe("AI が足したステップ");
        detail.Note.ShouldBe("編集中");
    }

    [Fact]
    public async Task ReloadAfterSync_詳細ペインのタスクを受け取ったときだけ_ステップを項目を作り直さずに合わせ_編集中のタイトルは残す()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V" };
        var editing = new TaskStep { TaskId = task.Id, Title = "編集前", SortKey = "a" };
        var other = new TaskStep { TaskId = task.Id, Title = "そのまま", SortKey = "b" };
        IReadOnlyList<TaskStep> stored = [editing, other];
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns(_ => [task]);
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(_ => task);
        steps.GetByTaskAsync(task.Id, Arg.Any<CancellationToken>()).Returns(_ => stored);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        var detail = viewModel.Detail!;
        await detail.LoadStepsCommand.ExecuteAsync(null);
        var editingItem = detail.Steps[0];
        var otherItem = detail.Steps[1];
        editingItem.Title = "入力中";

        // 詳細ペインのタスクは変わっていない（ほかのタスクを受け取った）ので、ステップは読み直さない
        stored = [];
        await viewModel.ReloadAfterSyncAsync();
        detail.Steps.Count.ShouldBe(2);

        // 詳細ペインのタスクを受け取った：消えたステップは除き、残ったステップは同じ項目のまま中身を変える
        var added = new TaskStep { TaskId = task.Id, Title = "足された", SortKey = "c" };
        stored =
        [
            new TaskStep { Id = editing.Id, TaskId = task.Id, Title = "受け取った", SortKey = "a" },
            new TaskStep { Id = other.Id, TaskId = task.Id, Title = "受け取った 2", SortKey = "b", IsCompleted = true },
            added,
        ];
        task = new TaskItem { Id = task.Id, ListId = workList.Id, Title = "A", SortKey = "V", UpdatedAt = Received(1) };
        await viewModel.ReloadAfterSyncAsync();

        detail.Steps.Select(s => s.Id).ShouldBe([editing.Id, other.Id, added.Id]);
        detail.Steps[0].ShouldBeSameAs(editingItem);
        editingItem.Title.ShouldBe("入力中");
        detail.Steps[1].ShouldBeSameAs(otherItem);
        otherItem.Title.ShouldBe("受け取った 2");
        otherItem.IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshIfDayChanged_一覧を読み込む前と日付が同じ間は_読み込み直さない()
    {
        (await viewModel.RefreshIfDayChangedAsync()).ShouldBeFalse();
        await items.DidNotReceiveWithAnyArgs().GetSmartListAsync(default, default, TestContext.Current.CancellationToken);

        await viewModel.InitializeAsync("タスク");
        items.ClearReceivedCalls();

        (await viewModel.RefreshIfDayChangedAsync()).ShouldBeFalse();
        await items.DidNotReceiveWithAnyArgs().GetSmartListAsync(default, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RefreshIfDayChanged_日付が変わったら今日の予定が空になり_編集中のメモを保存して詳細ペインを閉じる()
    {
        var day1 = clock.Today;
        var task = new TaskItem { ListId = defaultList.Id, Title = "牛乳", SortKey = "V", MyDayDate = day1 };
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);
        items.GetSmartListAsync(SmartListKind.MyDay, day1, Arg.Any<CancellationToken>()).Returns([task]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedTask = viewModel.ActiveTasks.ShouldHaveSingleItem();
        var detail = viewModel.Detail!;
        detail.Note = "編集中";

        clock.Today.Returns(day1.AddDays(1));
        (await viewModel.RefreshIfDayChangedAsync()).ShouldBeTrue();
        await (detail.SaveChangesCommand.ExecutionTask ?? Task.CompletedTask);

        viewModel.ActiveTasks.ShouldBeEmpty();
        viewModel.IsDetailOpen.ShouldBeFalse();
        task.Note.ShouldBe("編集中");
        task.MyDayDate.ShouldBe(day1);

        // 新しい日で読み込んだので、もう読み込み直さない
        (await viewModel.RefreshIfDayChangedAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshIfDayChanged_一覧に残るタスクは_詳細ペインを開いたまま編集中の内容を残し_今日の予定の印を外す()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V", MyDayDate = clock.Today };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns([task]);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        var detail = viewModel.Detail!;
        detail.IsInMyDay.ShouldBeTrue();
        detail.Note = "編集中";

        clock.Today.Returns(clock.Today.AddDays(1));
        (await viewModel.RefreshIfDayChangedAsync()).ShouldBeTrue();

        viewModel.Detail.ShouldBeSameAs(detail);
        detail.Note.ShouldBe("編集中");
        detail.IsInMyDay.ShouldBeFalse();
        viewModel.ActiveTasks[0].IsInMyDay.ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshIfDayChanged_読み込みに失敗したら_次に呼んだときにまた読み込む()
    {
        await viewModel.InitializeAsync("タスク");
        var day2 = clock.Today.AddDays(1);
        clock.Today.Returns(day2);
        items.GetSmartListAsync(SmartListKind.MyDay, day2, Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException(), _ => []);

        await Should.ThrowAsync<InvalidOperationException>(viewModel.RefreshIfDayChangedAsync);
        (await viewModel.RefreshIfDayChangedAsync()).ShouldBeTrue();
    }

    private static DateTimeOffset Received(int day) => new(2026, 12, day, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SaveDetailChanges_詳細ペインで編集中のタイトルとメモを保存する()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V" };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns([task]);
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        viewModel.Detail!.Note = "メモ";

        await viewModel.SaveDetailChangesAsync();

        task.Note.ShouldBe("メモ");
        viewModel.Detail.HasUnsavedChanges.ShouldBeFalse();
    }

    [Fact]
    public async Task SaveDetailChanges_入力中のタイトルの表示は変えずに保存し_空のタイトルは保存しない()
    {
        var task = new TaskItem { ListId = workList.Id, Title = "A", SortKey = "V" };
        items.GetByListAsync(workList.Id, Arg.Any<CancellationToken>()).Returns([task]);
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.Lists[1];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        var detail = viewModel.Detail!;

        // 次の単語の前の空白まで打ったところ
        detail.Title = "Buy milk ";
        await viewModel.SaveDetailChangesAsync();

        task.Title.ShouldBe("Buy milk");
        detail.Title.ShouldBe("Buy milk ");
        detail.HasUnsavedChanges.ShouldBeFalse();

        // 全部消して打ち直しているところ
        detail.Title = "";
        await viewModel.SaveDetailChangesAsync();

        task.Title.ShouldBe("Buy milk");
        detail.Title.ShouldBe("");
    }
}
