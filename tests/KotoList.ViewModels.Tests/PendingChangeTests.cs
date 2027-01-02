using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

/// <summary>変更が終わる前や、同期で受け取ったあとに読み直しても、画面が変える前の内容のままにならないこと（設計書 7.2）。</summary>
public sealed class PendingChangeTests
{
    private static readonly DateOnly Today = new(2027, 1, 2);
    private static readonly DateOnly Due = new(2027, 2, 3);

    private readonly List<TaskList> storedLists;
    private readonly List<TaskItem> stored;
    private readonly List<TaskStep> storedSteps;
    private readonly GateLock dataLock = new();
    private readonly TaskService taskService;
    private readonly MainViewModel viewModel;

    /// <summary>次からの読み込みが、読んでから結果を返すまでの待ち（1 回に 1 つ使う）。</summary>
    private readonly Queue<Task> listReads = [];
    private readonly Queue<Task> taskReads = [];
    private readonly Queue<Task> stepReads = [];

    public PendingChangeTests()
    {
        var clock = Substitute.For<IClock>();
        var savedAt = new DateTimeOffset(2027, 1, 2, 3, 0, 0, TimeSpan.Zero);
        clock.Today.Returns(Today);
        clock.UtcNow.Returns(new DateTimeOffset(2027, 1, 2, 3, 0, 0, TimeSpan.Zero));
        storedLists =
        [
            new TaskList { Name = "タスク", IsDefault = true, SortKey = "V" },
            new TaskList { Name = "仕事", SortKey = "W" },
        ];
        stored =
        [
            new TaskItem { ListId = storedLists[0].Id, Title = "A", SortKey = "V" },
            new TaskItem { ListId = storedLists[0].Id, Title = "B", SortKey = "W" },
            new TaskItem { ListId = storedLists[0].Id, Title = "C", SortKey = "X" },
            new TaskItem { ListId = storedLists[1].Id, Title = "D", SortKey = "V" },
        ];
        storedSteps = [new TaskStep { TaskId = stored[0].Id, Title = "ステップ", SortKey = "V" }];

        var lists = Substitute.For<ITaskListRepository>();
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns(_ => ReadAsync<IReadOnlyList<TaskList>>(
            [.. storedLists.Where(l => !l.IsDeleted).OrderBy(l => l.SortKey, StringComparer.Ordinal).Select(Copy)], listReads));
        lists.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(c => storedLists.Where(l => l.Id == c.Arg<Guid>() && !l.IsDeleted).Select(Copy).SingleOrDefault());
        lists.UpsertAsync(Arg.Any<TaskList>(), Arg.Any<CancellationToken>()).Returns(c => Store(storedLists, Copy(c.Arg<TaskList>())));
        lists.SoftDeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c =>
        {
            storedLists.RemoveAll(l => l.Id == c.Arg<Guid>());
            return Task.CompletedTask;
        });

        var items = Substitute.For<ITaskItemRepository>();
        items.GetSmartListAsync(Arg.Any<SmartListKind>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        items.GetByListAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c => ReadAsync<IReadOnlyList<TaskItem>>(
            [.. stored.Where(t => t.ListId == c.Arg<Guid>()).OrderBy(t => t.SortKey, StringComparer.Ordinal).Select(Copy)], taskReads));
        items.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(c => stored.Where(t => t.Id == c.Arg<Guid>()).Select(Copy).SingleOrDefault());
        items.UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>()).Returns(c =>
        {
            // 本物と同じように、更新日時は、データベースには細かい桁を切り捨てて入る
            var item = c.Arg<TaskItem>();
            item.UpdatedAt = savedAt.AddTicks(1);
            var copy = Copy(item);
            copy.UpdatedAt = savedAt;
            return Store(stored, copy);
        });

        var steps = Substitute.For<ITaskStepRepository>();
        steps.GetByTaskAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c => ReadAsync<IReadOnlyList<TaskStep>>(
            [.. storedSteps.Where(s => s.TaskId == c.Arg<Guid>()).Select(Copy)], stepReads));
        steps.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(c => storedSteps.Where(s => s.Id == c.Arg<Guid>()).Select(Copy).SingleOrDefault());
        steps.UpsertAsync(Arg.Any<TaskStep>(), Arg.Any<CancellationToken>()).Returns(c => Store(storedSteps, Copy(c.Arg<TaskStep>())));

        taskService = new TaskService(lists, items, steps, Substitute.For<IReminderScheduler>(), clock, dataLock);
        viewModel = new MainViewModel(
            lists, items, steps, taskService, Substitute.For<IAppSettings>(), Substitute.For<ISoundEffects>(), clock, new ManualTimeProvider());
    }

    // ---- 終わっていない変更 ----

    [Fact]
    public Task 期限の保存を待つ間に一覧を読み直しても_終わったら新しい期限が出る() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var release = dataLock.Hold();
        var saving = viewModel.Detail!.SetDueDateCommand.ExecuteAsync(Due);

        // 一覧を切り替えて戻る。保存が終わるのを待たせない
        viewModel.SelectedNavItem = viewModel.Lists[1];
        viewModel.SelectedNavItem = viewModel.Lists[0];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.ActiveTasks[0].DueDate.ShouldBeNull();

        release.SetResult();
        await saving;
        await Settle();
        viewModel.ActiveTasks[0].DueDate.ShouldBe(Due);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        viewModel.Detail!.DueDate.ShouldBe(Due);
    });

    [Fact]
    public Task 保存を待つ間に別のタスクを選んで戻っても_終わったら新しい内容が出る() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var release = dataLock.Hold();
        var saving = Task.WhenAll(
            viewModel.Detail!.SetDueDateCommand.ExecuteAsync(Due),
            viewModel.Detail.ToggleStepCompletedCommand.ExecuteAsync(viewModel.Detail.Steps[0]));
        viewModel.SelectedTask = viewModel.ActiveTasks[1];
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        viewModel.Detail!.Note = "入力中";

        release.SetResult();
        await saving;
        await Settle();
        (viewModel.Detail.DueDate, viewModel.Detail.Steps.ShouldHaveSingleItem().IsCompleted, viewModel.Detail.Note)
            .ShouldBe((Due, true, "入力中"));
    });

    [Fact]
    public Task タスクの並べ替えの保存を待つ間に読み直しても_終わったら並べ替えた順になる() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var release = dataLock.Hold();
        viewModel.ActiveTasks.Move(0, 2);
        var saving = viewModel.SaveTaskOrderAsync(viewModel.ActiveTasks[2]);
        await viewModel.ReloadAfterExternalChangeAsync();

        release.SetResult();
        await saving;
        await Settle();
        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["B", "C", "A"]);
    });

    [Fact]
    public Task タスクの追加が終わる前に並べ替えても_画面と保存した順がそろう() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var release = dataLock.Hold();
        viewModel.NewTaskTitle = "追加";
        var adding = viewModel.AddTaskCommand.ExecuteAsync(null);
        viewModel.ActiveTasks.Move(0, 2);
        var moving = viewModel.SaveTaskOrderAsync(viewModel.ActiveTasks[2]);
        release.SetResult();
        await Task.WhenAll(adding, moving);
        await Settle();

        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["B", "C", "A", "追加"]);
        var saved = stored.Where(t => t.ListId == storedLists[0].Id).ToList();
        saved.OrderBy(t => t.SortKey, StringComparer.Ordinal).Select(t => t.Title).ShouldBe(["B", "C", "A", "追加"]);
        saved.Select(t => t.SortKey).ShouldBeUnique();
    });

    [Fact]
    public Task 終わった変更が表示と同じなら_一覧を作り直さない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var release = dataLock.Hold();
        var saving = taskService.SetDueDateAsync(stored[3].Id, Due, TestContext.Current.CancellationToken);
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        var shown = viewModel.ActiveTasks.ToList();

        release.SetResult();
        await saving;
        await Settle();
        viewModel.ActiveTasks.ShouldBe(shown);
    });

    [Fact]
    public Task 自分で変えたタスクがあっても_表示と同じなら_一覧を作り直さない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var first = dataLock.Hold();
        var saving = viewModel.Detail!.SetDueDateCommand.ExecuteAsync(Due);
        var other = taskService.SetDueDateAsync(stored[3].Id, Due, TestContext.Current.CancellationToken);
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);

        // 詳細ペインの変更は画面に出て、ほかのリストの変更がまだ残っている
        var second = dataLock.Hold();
        first.SetResult();
        await saving;
        viewModel.ActiveTasks[0].DueDate.ShouldBe(Due);
        var shown = viewModel.ActiveTasks.ToList();

        second.SetResult();
        await other;
        await Settle();
        viewModel.ActiveTasks.ShouldBe(shown);
    });

    // 読み直しが割り込めるように、これだけは画面のスレッドの代わりを使わない
    [Fact]
    public async Task 読んだ内容を一覧に入れている間に変更が終わっても_古い内容で上書きしない()
    {
        await OpenAsync();
        var release = dataLock.Hold();
        var saving = taskService.SetDueDateAsync(stored[1].Id, Due, TestContext.Current.CancellationToken);
        viewModel.ActiveTasks.CollectionChanged += (_, _) =>
        {
            if (release.TrySetResult())
            {
                // 変更が終わり、読み直しが始まっていれば終わるまで待つ
                Thread.Sleep(200);
            }
        };
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        await saving;
        await Settle();

        viewModel.ActiveTasks.Select(t => (t.Title, t.DueDate)).ShouldBe([("A", null), ("B", Due), ("C", null)]);
    }

    [Fact]
    public Task 待つ間に別のリストへ移ったら_移った先の一覧のままにする() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var release = dataLock.Hold();
        var saving = viewModel.Detail!.SetDueDateCommand.ExecuteAsync(Due);
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.SelectedNavItem = viewModel.Lists[1];

        release.SetResult();
        await saving;
        await Settle();
        viewModel.ActiveTasks.ShouldHaveSingleItem().Title.ShouldBe("D");
    });

    // ---- 読んでいる間に終わった変更 ----

    [Fact]
    public Task 二回目の読み込みの間にも変更が終わったら_もう一度読む() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var (first, second) = (Hold(taskReads), Hold(taskReads));
        var reloading = viewModel.ReloadTasksCommand.ExecuteAsync(null);
        await taskService.SetDueDateAsync(stored[0].Id, Due, TestContext.Current.CancellationToken);
        first.SetResult();
        await Settle();
        await taskService.SetDueDateAsync(stored[1].Id, Due, TestContext.Current.CancellationToken);
        second.SetResult();
        await reloading;

        viewModel.ActiveTasks.Select(t => t.DueDate).ShouldBe([Due, Due, null]);
    });

    [Fact]
    public Task 読み直している間に別のリストへ移ったら_古い一覧を出さない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var (first, second) = (Hold(taskReads), Hold(taskReads));
        var reloading = viewModel.ReloadTasksCommand.ExecuteAsync(null);
        await taskService.SetDueDateAsync(stored[0].Id, Due, TestContext.Current.CancellationToken);
        first.SetResult();
        await Settle();
        viewModel.SelectedNavItem = viewModel.Lists[1];
        second.SetResult();
        await reloading;
        await Settle();

        viewModel.ActiveTasks.ShouldHaveSingleItem().Title.ShouldBe("D");
    });

    [Fact]
    public Task ステップを読んでいる間に完了にしたら_完了が出る() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        viewModel.SelectedTask = viewModel.ActiveTasks[1];
        var reading = Hold(stepReads);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        await taskService.SetStepCompletedAsync(storedSteps[0].Id, true, TestContext.Current.CancellationToken);
        reading.SetResult();
        await Settle();

        viewModel.Detail!.Steps.ShouldHaveSingleItem().IsCompleted.ShouldBeTrue();
    });

    [Fact]
    public Task 詳細ペインを読み直している間に変更が終わったら_もう一度読む() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var reading = Hold(stepReads);
        var reloading = viewModel.ReloadAfterExternalChangeAsync();
        await taskService.SetDueDateAsync(stored[0].Id, Due, TestContext.Current.CancellationToken);
        reading.SetResult();
        await reloading;

        viewModel.Detail!.DueDate.ShouldBe(Due);
    });

    // ---- 同期 ----

    [Theory]
    [InlineData(" ")]
    [InlineData("\u3000")]
    public Task 読み直しても_入力中の末尾の空白は消えない(string space) => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var detail = viewModel.Detail!;
        detail.Title += space;
        detail.Steps[0].Title += space;
        await viewModel.ReloadAfterSyncAsync();
        (detail.Title, detail.Steps[0].Title).ShouldBe(("A" + space, "ステップ" + space));

        // 同期の前に保存したあとも残る
        detail.Title += "B" + space;
        await viewModel.SaveDetailChangesAsync();
        await viewModel.ReloadAfterSyncAsync();
        detail.Title.ShouldBe("A" + space + "B" + space);
    });

    [Fact]
    public Task 変更を待つ間に開いて打った末尾の空白は_終わっても消えない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        viewModel.SelectedTask = viewModel.ActiveTasks[1];
        var release = dataLock.Hold();
        var saving = taskService.SetDueDateAsync(stored[0].Id, Due, TestContext.Current.CancellationToken);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        viewModel.Detail!.Title += " ";

        release.SetResult();
        await saving;
        await Settle();
        (viewModel.Detail.Title, viewModel.Detail.DueDate).ShouldBe(("A ", Due));
    });

    [Fact]
    public Task 空白だけを足したタイトルは_ほかの端末で変わったら_新しい内容にする() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        viewModel.Detail!.Title += " ";
        stored[0].Title = "A2";
        await viewModel.ReloadAfterSyncAsync();

        viewModel.Detail.Title.ShouldBe("A2");
    });

    [Fact]
    public Task 同期で受け取ったあと_先に一覧を読み直していても_詳細ペインに出る() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();

        // 同期が保存して、画面に伝える前に、ほかの操作で一覧を読み直した
        stored[0].Title = "A2";
        stored[0].Note = "ほかの端末のメモ";
        stored[0].DueDate = Due;
        stored[0].UpdatedAt = new DateTimeOffset(2027, 1, 2, 4, 0, 0, TimeSpan.Zero);
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        await viewModel.ReloadAfterSyncAsync();

        (viewModel.Detail!.Title, viewModel.Detail.Note, viewModel.Detail.DueDate).ShouldBe(("A2", "ほかの端末のメモ", Due));
    });

    // ---- 入力欄に出すと変わる文字 ----

    [Theory]
    [InlineData("A", "一行目\n二行目")]
    [InlineData("A", "一行目\r\n二行目")]
    [InlineData("A", "一行目\r二行目")]
    [InlineData("A", "\n")]
    [InlineData("A\nB", "")]
    [InlineData(" A ", " 字下げ ")]
    public Task 触っていない入力欄は_開いても_同期の前も_保存し直さず_ほかの変更を消さない(string title, string note) => ScreenContext.RunAsync(async _ =>
    {
        stored[0].Title = title;
        stored[0].Note = note;
        storedSteps[0].Title = title;
        BindLikeTextBoxes();
        await OpenAsync();
        var before = taskService.ChangeVersion;
        viewModel.Detail!.HasUnsavedChanges.ShouldBeFalse();
        await viewModel.SaveDetailChangesAsync();
        viewModel.SelectedTask = viewModel.ActiveTasks[1];
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        await Settle();
        taskService.ChangeVersion.ShouldBe(before);

        // 開いたままの間に、ほかの端末が変えた
        stored[0].Title = "A2";
        stored[0].Note = note + "\nほかの端末の行";
        storedSteps[0].Title = "ステップ 2";
        await viewModel.SaveDetailChangesAsync();
        await viewModel.ReloadAfterSyncAsync();
        taskService.ChangeVersion.ShouldBe(before);
        (viewModel.Detail!.Title, viewModel.Detail.Steps[0].Title).ShouldBe(("A2", "ステップ 2"));
        viewModel.Detail.Note.ShouldEndWith("\rほかの端末の行");
    });

    [Fact]
    public Task メモは_改行を_LF_にそろえて保存する() => ScreenContext.RunAsync(async _ =>
    {
        BindLikeTextBoxes();
        await OpenAsync();
        viewModel.Detail!.Note = "一行目\r二行目";
        await viewModel.Detail.SaveNoteCommand.ExecuteAsync(null);
        stored[0].Note.ShouldBe("一行目\n二行目");
        viewModel.Detail.HasUnsavedChanges.ShouldBeFalse();
    });

    [Theory]
    [InlineData("\r")]
    [InlineData("  ")]
    public Task 空のメモに打った改行と空白は_読み直しても消えない(string typed) => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        viewModel.Detail!.Note = typed;
        await viewModel.SaveDetailChangesAsync();
        await viewModel.ReloadAfterSyncAsync();
        viewModel.Detail.Note.ShouldBe(typed);
    });

    public static IEnumerable<TheoryDataRow<int>> Seeds => Enumerable.Range(0, 200).Select(i => new TheoryDataRow<int>(i));

    /// <summary>
    /// 打つ、ほかの端末が変える、保存する、読み直す、開き直すを、いろいろな順に重ねる。最後に残るのは、いつも最後に変えたほうになる
    /// （まだ保存していない入力がある欄では、入力のほう）。
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public Task 入力とほかの端末の変更を重ねても_どちらも知らないうちに消えない(int seed) => ScreenContext.RunAsync(async _ =>
    {
        var random = new Random(seed);
        string[] pieces = ["あ", "b", " ", "\n", "\r\n", "\u3000"];
        string Piece(int i) => pieces[random.Next(pieces.Length)] + i;
        var (title, note) = ("A", "");
        var (titleTyped, noteTyped) = (false, false);
        var history = new List<string>();
        BindLikeTextBoxes();
        await OpenAsync();
        for (var i = 0; i < 20; i++)
        {
            var detail = viewModel.Detail!;
            var action = random.Next(8);
            history.Add($"{action}");
            switch (action)
            {
                case 0:
                    // 空白だけを足したものは、編集したとはみなさない
                    var shown = detail.Title;
                    detail.Title += pieces[random.Next(3)];
                    titleTyped |= !Same(shown, detail.Title);
                    title = titleTyped ? detail.Title : title;
                    break;
                case 1:
                    detail.Note += Piece(i);
                    (note, noteTyped) = (detail.Note, true);
                    break;
                case 2:
                    stored[0].Title = "X" + Piece(i);
                    title = titleTyped ? title : stored[0].Title;
                    break;
                case 3:
                    stored[0].Note = "Y" + Piece(i);
                    note = noteTyped ? note : stored[0].Note!;
                    break;
                case 4:
                    // 同期か、ほかのプロセスの変更を反映するとき
                    await viewModel.SaveDetailChangesAsync();
                    (titleTyped, noteTyped) = (false, false);
                    var (shownTitle, shownNote) = (detail.Title, detail.Note);
                    await viewModel.ReloadAfterSyncAsync();
                    if (Same(shownTitle, stored[0].Title) && Same(shownNote, stored[0].Note))
                    {
                        // 変わっていなければ、打っている途中の空白と改行もそのまま
                        (detail.Title, detail.Note).ShouldBe((shownTitle, shownNote), string.Join(",", history));
                    }

                    break;
                case 5:
                    // 読み直すだけ（打った文字は残る）
                    await viewModel.ReloadAfterSyncAsync();
                    break;
                case 6:
                    // カーソルを外す
                    await detail.SaveChangesCommand.ExecuteAsync(null);
                    (titleTyped, noteTyped) = (false, false);
                    break;
                default:
                    viewModel.SelectedTask = viewModel.ActiveTasks[1];
                    await taskService.WhenChangesFinishedAsync();
                    viewModel.SelectedTask = viewModel.ActiveTasks[0];
                    (titleTyped, noteTyped) = (false, false);
                    break;
            }
        }

        await viewModel.SaveDetailChangesAsync();
        await viewModel.ReloadAfterSyncAsync();
        foreach (var (name, actual, expected) in new[]
        {
            ("保存したタイトル", stored[0].Title, title), ("出ているタイトル", viewModel.Detail!.Title, title),
            ("保存したメモ", stored[0].Note, note), ("出ているメモ", viewModel.Detail.Note, note),
        })
        {
            OneForm(actual).ShouldBe(OneForm(expected), $"{name} {string.Join(",", history)}");
        }

        static bool Same(string? a, string? b) => OneForm(a) == OneForm(b);

        // 前後の空白と、改行の種類の違いは、同じ内容とみなす
        static string OneForm(string? text) => TextBoxText(text ?? "").Replace('\r', ' ').Trim();
    });

    // ---- 左側のリスト ----

    [Fact]
    public Task リストを読んでいる間に作ったリストは_消えない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var reading = Hold(listReads);
        var reloading = viewModel.ReloadAfterExternalChangeAsync();
        await viewModel.CreateListCommand.ExecuteAsync("新しい");
        reading.SetResult();
        await reloading;

        viewModel.Lists.Select(l => l.Name).ShouldBe(["タスク", "仕事", "新しい"]);
        viewModel.SelectedNavItem!.Name.ShouldBe("新しい");
    });

    [Fact]
    public Task 作ったリストを先に読み直していても_二重にならない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var reloading = Task.CompletedTask;
        taskService.DataChanged += (_, _) => reloading = viewModel.ReloadAfterExternalChangeAsync();
        await viewModel.CreateListCommand.ExecuteAsync("新しい");
        await reloading;

        viewModel.Lists.Select(l => l.Name).ShouldBe(["タスク", "仕事", "新しい"]);
        viewModel.SelectedNavItem.ShouldBeSameAs(viewModel.Lists[2]);
    });

    [Fact]
    public Task リストを続けて読み直したとき_先に読んだ古い一覧で上書きしない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var reading = Hold(listReads);
        var older = viewModel.ReloadAfterExternalChangeAsync();
        storedLists.RemoveAt(1); // 別のプロセスか同期が削除した
        await viewModel.ReloadAfterExternalChangeAsync();
        reading.SetResult();
        await older;

        viewModel.Lists.ShouldHaveSingleItem().Name.ShouldBe("タスク");
    });

    [Fact]
    public Task リストを読んでいる間にデータを置き換えたら_置き換える前のリストに戻らない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var reading = Hold(listReads);
        var older = viewModel.ReloadAfterExternalChangeAsync();
        storedLists[1] = new TaskList { Name = "復元", SortKey = "W" }; // バックアップを読み込んだ
        await viewModel.InitializeAsync("タスク");
        reading.SetResult();
        await older;

        viewModel.Lists.Select(l => l.Name).ShouldBe(["タスク", "復元"]);
    });

    [Fact]
    public Task リストを読んでいる間に削除したリストは_戻らない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        viewModel.SelectedNavItem = viewModel.Lists[1];
        var reading = Hold(listReads);
        var reloading = viewModel.ReloadAfterExternalChangeAsync();
        await viewModel.DeleteSelectedListCommand.ExecuteAsync(null);
        reading.SetResult();
        await reloading;

        viewModel.Lists.ShouldHaveSingleItem().Name.ShouldBe("タスク");
    });

    [Fact]
    public Task リストの削除を待つ間に別のリストを選んでも_選んだリストは消えない() => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        viewModel.SelectedNavItem = viewModel.Lists[1];
        var release = dataLock.Hold();
        var deleting = viewModel.DeleteSelectedListCommand.ExecuteAsync(null);
        viewModel.SelectedNavItem = viewModel.Lists[0];
        release.SetResult();
        await deleting;

        viewModel.Lists.ShouldHaveSingleItem().Name.ShouldBe("タスク");
        viewModel.SelectedNavItem!.Name.ShouldBe("タスク");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task リストの並べ替えの保存を待つ間に読み直しても_終わったら並べ替えた順になる(bool startsReadingFirst) => ScreenContext.RunAsync(async _ =>
    {
        await OpenAsync();
        var reading = Hold(listReads);
        var reloading = startsReadingFirst ? viewModel.ReloadAfterExternalChangeAsync() : null;
        var release = dataLock.Hold();
        var moving = viewModel.MoveListAsync(viewModel.Lists[0], 1);
        reloading ??= viewModel.ReloadAfterExternalChangeAsync();
        reading.SetResult();
        await reloading;
        release.SetResult();
        await moving;

        viewModel.Lists.Select(l => l.Name).ShouldBe(["仕事", "タスク"]);
        viewModel.Lists.Select(l => l.List!.SortKey).ShouldBeInOrder(SortDirection.Ascending, StringComparer.Ordinal);
    });

    private static TaskCompletionSource Hold(Queue<Task> reads)
    {
        var hold = new TaskCompletionSource();
        reads.Enqueue(hold.Task);
        return hold;
    }

    private static async Task<T> ReadAsync<T>(T found, Queue<Task> waits)
    {
        if (waits.TryDequeue(out var wait))
        {
            await wait;
        }

        return found;
    }

    private static Task Store<T>(List<T> all, T entity)
        where T : SyncEntity
    {
        var index = all.FindIndex(e => e.Id == entity.Id);
        if (index < 0)
        {
            all.Add(entity);
        }
        else
        {
            all[index] = entity;
        }

        return Task.CompletedTask;
    }

    private static string TextBoxText(string text) => text.Replace("\r\n", "\r", StringComparison.Ordinal).Replace('\n', '\r');

    /// <summary>
    /// 画面の入力欄と同じように、表示した文字を書き戻す（WinUI の <c>TextBox</c> は、改行を CR に変える）。
    /// </summary>
    private void BindLikeTextBoxes()
    {
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Detail) && viewModel.Detail is { } opened)
            {
                Bind(opened);
            }
        };
        if (viewModel.Detail is { } detail)
        {
            Bind(detail);
        }

        static void Bind(TaskDetailViewModel detail)
        {
            Echo(detail);
            detail.PropertyChanged += (_, _) => Echo(detail);
            detail.Steps.CollectionChanged += (_, _) => Echo(detail);
        }

        static void Echo(TaskDetailViewModel detail)
        {
            detail.Title = TextBoxText(detail.Title);
            detail.Note = TextBoxText(detail.Note);
            foreach (var step in detail.Steps)
            {
                step.Title = TextBoxText(step.Title);
            }
        }
    }

    /// <summary>進められる処理を、すべて進める。</summary>
    private static Task Settle() => Task.Delay(100, TestContext.Current.CancellationToken);

    /// <summary>既定のリストの A を、詳細ペインに開く。</summary>
    private async Task OpenAsync()
    {
        await viewModel.InitializeAsync("タスク");
        await viewModel.ShowTaskAsync(stored[0].Id);
        viewModel.Detail!.Steps.Count.ShouldBe(1);
    }

    private static TaskList Copy(TaskList l) => new() { Id = l.Id, Name = l.Name, IsDefault = l.IsDefault, SortKey = l.SortKey };

    private static TaskItem Copy(TaskItem t) =>
        new()
        {
            Id = t.Id,
            ListId = t.ListId,
            Title = t.Title,
            Note = t.Note,
            DueDate = t.DueDate,
            SortKey = t.SortKey,
            UpdatedAt = t.UpdatedAt,
        };

    private static TaskStep Copy(TaskStep s) =>
        new() { Id = s.Id, TaskId = s.TaskId, Title = s.Title, IsCompleted = s.IsCompleted, SortKey = s.SortKey };

    /// <summary>ほかのプロセスが使っている間、取れないロック。</summary>
    private sealed class GateLock : IDataLock
    {
        private Task released = Task.CompletedTask;

        /// <summary>ほかのプロセスが使っていることにする。返したものを終わらせると取れる。</summary>
        public TaskCompletionSource Hold()
        {
            var hold = new TaskCompletionSource();
            released = hold.Task;
            return hold;
        }

        public async Task<IDisposable> AcquireAsync(CancellationToken ct = default, TimeSpan? maxWait = null)
        {
            await released;
            return Substitute.For<IDisposable>();
        }
    }
}
