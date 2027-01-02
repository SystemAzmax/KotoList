using System.Diagnostics;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

/// <summary>詳細ペインを閉じたあとの保存や、タスクの追加に失敗しても、入力した文字が消えず、ほかの変更も上書きしないこと。</summary>
public sealed class UnsavedInputTests : IDisposable
{
    private readonly ITaskStepRepository steps = Substitute.For<ITaskStepRepository>();
    private readonly SynchronizationContext? originalContext = SynchronizationContext.Current;
    private readonly PostedExceptions posted = new();
    private readonly List<TaskList> storedLists;
    private readonly List<TaskItem> stored;
    private readonly List<TaskStep> storedSteps = [];
    private readonly MainViewModel viewModel;
    private readonly TaskService taskService;
    private readonly SaveBeforeExit saver;
    private readonly TestLock dataLock = new();
    private readonly ManualTimeProvider time = new();

    /// <summary>タスクとステップの保存の結果（null なら成功）。完了していなければ、終わるまで保存の途中になる。</summary>
    private Task? saveResult;

    /// <summary>次からの保存の結果（1 回ごと）。無くなったら <see cref="saveResult"/> を使う。</summary>
    private readonly Queue<Task> nextSaves = [];

    /// <summary>ステップを書き込んだあと、保存が終わるまでの待ち。</summary>
    private Task? afterStepWritten;

    /// <summary>タスクを書き込んだあと、保存が終わる前に行うこと（1 回だけ）。</summary>
    private Func<Task>? afterTaskWritten;

    /// <summary>リストのタスクを読んでから、結果を返すまでの待ち（1 回だけ）。</summary>
    private Task? nextListRead;

    /// <summary>タスクを読んでから、結果を返すまでの待ち（1 回だけ）。</summary>
    private Task? nextRead;

    public UnsavedInputTests()
    {
        // コマンドの Execute の例外は async void から投げ直される。画面と同じように、同期コンテキストで受ける
        SynchronizationContext.SetSynchronizationContext(posted);

        var clock = Substitute.For<IClock>();
        clock.Today.Returns(new DateOnly(2027, 1, 2));
        clock.UtcNow.Returns(new DateTimeOffset(2027, 1, 2, 3, 0, 0, TimeSpan.Zero));
        var list = new TaskList { Name = "タスク", IsDefault = true, SortKey = "V" };
        storedLists = [list, new TaskList { Name = "仕事", SortKey = "W" }];
        stored =
        [
            new TaskItem { ListId = list.Id, Title = "A", Note = "元のメモ", SortKey = "V" },
            new TaskItem { ListId = list.Id, Title = "B", SortKey = "W" },
        ];

        var lists = Substitute.For<ITaskListRepository>();
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns(_ => storedLists.ToList());
        var items = Substitute.For<ITaskItemRepository>();
        items.GetSmartListAsync(Arg.Any<SmartListKind>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        items.GetByListAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(async c =>
            {
                IReadOnlyList<TaskItem> found = stored.Where(t => t.ListId == c.Arg<Guid>()).Select(Copy).ToList();
                var wait = nextListRead;
                nextListRead = null;
                await (wait ?? Task.CompletedTask);
                return found;
            });
        items.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(async c =>
        {
            var item = stored.Where(t => t.Id == c.Arg<Guid>()).Select(Copy).SingleOrDefault();
            var wait = nextRead;
            nextRead = null;
            await (wait ?? Task.CompletedTask);
            return item;
        });
        items.UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>()).Returns(async c =>
        {
            var item = Copy(c.Arg<TaskItem>());
            await NextSave();
            var index = stored.FindIndex(t => t.Id == item.Id);
            if (index < 0)
            {
                stored.Add(item);
            }
            else
            {
                stored[index] = item;
            }

            var written = afterTaskWritten;
            afterTaskWritten = null;
            await (written?.Invoke() ?? Task.CompletedTask);
        });
        steps.GetByTaskAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(c => storedSteps.Where(s => s.TaskId == c.Arg<Guid>()).Select(Copy).ToList());
        steps.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(c => storedSteps.Where(s => s.Id == c.Arg<Guid>()).Select(Copy).SingleOrDefault());
        steps.UpsertAsync(Arg.Any<TaskStep>(), Arg.Any<CancellationToken>()).Returns(async c =>
        {
            var step = Copy(c.Arg<TaskStep>());
            await NextSave();
            storedSteps.RemoveAll(s => s.Id == step.Id);
            storedSteps.Add(step);
            await (afterStepWritten ?? Task.CompletedTask);
        });

        taskService = new TaskService(lists, items, steps, Substitute.For<IReminderScheduler>(), clock, dataLock);
        viewModel = new MainViewModel(
            lists, items, steps, taskService, Substitute.For<IAppSettings>(), Substitute.For<ISoundEffects>(), clock, time);
        saver = new SaveBeforeExit(viewModel, taskService, Settle);
    }

    public void Dispose() => SynchronizationContext.SetSynchronizationContext(originalContext);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 別のタスクを選んだあとに保存に失敗しても_開き直すと入力が残っている(bool startsSavingFirst)
    {
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        saveResult = saving.Task;
        detail.Note = "新しいメモ";
        if (startsSavingFirst)
        {
            // 入力欄からフォーカスが外れて保存が始まったあとに、別のタスクが選ばれる
            detail.SaveNoteCommand.Execute(null);
        }

        Select(1);
        saving.SetException(new IOException());

        (await posted.First.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).ShouldBeOfType<IOException>();
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeTrue();

        // 失敗を知らせるときに一覧を読み込み直しても残り、開き直すと出る
        await viewModel.ReloadAfterExternalChangeAsync();
        Select(0);
        viewModel.Detail!.Note.ShouldBe("新しいメモ");
        viewModel.Detail.HasUnsavedChanges.ShouldBeTrue();
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();

        // 保存できるようになったら、次に切り替えたときに保存する
        saveResult = null;
        Select(1);
        stored[0].Note.ShouldBe("新しいメモ");
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
    }

    [Fact]
    public async Task 開き直したときに_編集していないほうは新しい内容にする()
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Note = "新しいメモ";
        Select(1);

        // ほかの端末でタイトルが変わった
        stored[0].Title = "A2";
        await viewModel.ReloadAfterSyncAsync();
        Select(0);

        (viewModel.Detail!.Title, viewModel.Detail.Note).ShouldBe(("A2", "新しいメモ"));
    }

    [Fact]
    public async Task 保存できたら_入力を残しておかない()
    {
        var detail = await OpenFirstAsync();
        detail.Note = "新しいメモ";

        Select(1);

        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
        Select(0);
        viewModel.Detail.ShouldNotBeSameAs(detail);
        viewModel.Detail!.Note.ShouldBe("新しいメモ");
    }

    [Fact]
    public async Task CloseDetailは_前に保存できなかった入力ももう一度保存し_できなければ失敗する()
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Note = "新しいメモ";
        Select(1);

        await Should.ThrowAsync<IOException>(viewModel.CloseDetailAsync);
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeTrue();

        saveResult = null;
        await viewModel.CloseDetailAsync();
        stored[0].Note.ShouldBe("新しいメモ");
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
    }

    [Fact]
    public async Task 前に保存に失敗していても_そのあと保存できていれば_CloseDetailは失敗しない()
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Note = "新しいメモ";
        Select(1);
        Select(0);
        saveResult = null;
        await viewModel.Detail!.SaveNoteCommand.ExecuteAsync(null);

        await viewModel.CloseDetailAsync();

        viewModel.Detail.ShouldBeNull();
        stored[0].Note.ShouldBe("新しいメモ");
    }

    [Fact]
    public async Task 別のタスクを選んだら_ステップのタイトルも保存し_できなければ残す()
    {
        var step = AddStoredStep();
        var detail = await OpenFirstAsync();
        detail.Steps.Single().Title = "新しいステップ";
        Select(1);
        storedSteps.Single().Title.ShouldBe("新しいステップ");

        Select(0);
        saveResult = Task.FromException(new IOException());
        viewModel.Detail!.Steps.Single().Title = "もっと新しいステップ";
        Select(1);
        viewModel.UnsavedInputTitles.ShouldBe(["A"]);
        Select(0);

        viewModel.Detail!.Steps.Single().Id.ShouldBe(step.Id);
        viewModel.Detail.Steps.Single().Title.ShouldBe("もっと新しいステップ");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ステップの入力中にタスクが削除されたら_入力を捨て_CloseDetailは失敗しない(bool failsToSave)
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        detail.Steps.Single().Title = "新しいステップ";
        detail.Note = "新しいメモ";
        if (failsToSave)
        {
            saveResult = Task.FromException(new IOException());
            Select(1);
            viewModel.HasUnsavedInputInClosedDetails.ShouldBeTrue();
        }

        stored.RemoveAt(0);
        storedSteps.Clear();
        await viewModel.ReloadAfterSyncAsync();

        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
        await viewModel.CloseDetailAsync();
    }

    [Fact]
    public async Task 保存できなかったあとにタスクが削除されても_CloseDetailは失敗しない()
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Steps.Single().Title = "新しいステップ";
        Select(1);

        stored.RemoveAt(0);
        storedSteps.Clear();
        await viewModel.CloseDetailAsync();

        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
    }

    [Fact]
    public async Task 保存できなかったステップだけが消えたら_そのステップの入力だけを捨てる()
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Steps.Single().Title = "新しいステップ";
        detail.Note = "新しいメモ";
        Select(1);

        storedSteps.Clear();
        saveResult = null;
        await viewModel.CloseDetailAsync();

        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
        stored[0].Note.ShouldBe("新しいメモ");
        storedSteps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 保存を待っている間に元のタスクへ戻っても_入力は古い内容に戻らない(bool succeeds)
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        saveResult = saving.Task;
        detail.Note = "新しいメモ";
        detail.Steps.Single().Title = "新しいステップ";

        // メモは同期の前の保存、ステップはフォーカスが外れたときの保存
        var saves = Task.WhenAll(viewModel.SaveDetailChangesAsync(), detail.SaveStepTitleCommand.ExecuteAsync(detail.Steps.Single()));
        Select(1);
        Select(0);
        await viewModel.ReloadAfterExternalChangeAsync();
        Shown().ShouldBe(("新しいメモ", "新しいステップ"));

        if (succeeds)
        {
            saving.SetResult();
            await saves;
            (stored[0].Note, storedSteps.Single().Title).ShouldBe(("新しいメモ", "新しいステップ"));
        }
        else
        {
            saving.SetException(new IOException());
            await Should.ThrowAsync<IOException>(saves);
            Select(1);
            viewModel.HasUnsavedInputInClosedDetails.ShouldBeTrue();
            Select(0);
        }

        Shown().ShouldBe(("新しいメモ", "新しいステップ"));

        (string, string) Shown() => (viewModel.Detail!.Note, viewModel.Detail.Steps.Single().Title);
    }

    [Fact]
    public async Task 保存を待っている間に一覧を読み込み直しても_保存できたあとに開くと新しい内容が出る()
    {
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        saveResult = saving.Task;
        detail.Note = "新しいメモ";
        Select(1);
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        saving.SetResult();
        await detail.SaveChangesCommand.ExecutionTask!;

        Select(0);

        viewModel.Detail!.Note.ShouldBe("新しいメモ");
    }

    [Fact]
    public async Task CloseDetailは_保存中のステップも待つ()
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        saveResult = saving.Task;
        detail.Steps.Single().Title = "新しいステップ";
        var step = detail.SaveStepTitleCommand.ExecuteAsync(detail.Steps.Single());

        var closing = viewModel.CloseDetailAsync();
        closing.IsCompleted.ShouldBeFalse();
        saving.SetResult();
        await closing;
        await step;

        storedSteps.Single().Title.ShouldBe("新しいステップ");
    }

    [Fact]
    public async Task 追加に失敗したステップの入力も残り_CloseDetailでもう一度追加する()
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.NewStepTitle = "足すステップ";
        await Should.ThrowAsync<IOException>(() => detail.AddStepCommand.ExecuteAsync(null));
        Select(1);
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeTrue();
        Select(0);
        viewModel.Detail!.NewStepTitle.ShouldBe("足すステップ");

        saveResult = null;
        await viewModel.CloseDetailAsync();

        storedSteps.Single().Title.ShouldBe("足すステップ");
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 保存できない間にほかで変わっていたら_上書きせずに_どちらを使うか選べる(bool usesInput)
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Note = "入力したメモ";
        detail.Steps.Single().Title = "入力したステップ";
        Select(1);

        // ほかの端末か AI が、同じ所を変えた
        saveResult = null;
        stored[0].Note = "ほかのメモ";
        storedSteps.Single().Title = "ほかのステップ";
        await Should.ThrowAsync<UnsavedInputConflictException>(viewModel.CloseDetailAsync);
        (stored[0].Note, storedSteps.Single().Title).ShouldBe(("ほかのメモ", "ほかのステップ"));

        // 開き直して別のタスクに移っても、選ぶまでは上書きしない
        await viewModel.ReloadAfterExternalChangeAsync();
        Select(0);
        viewModel.Detail!.ConflictText.ShouldBe("ほかのメモ\nほかのステップ");
        Select(1);
        stored[0].Note.ShouldBe("ほかのメモ");
        Select(0);
        (viewModel.Detail!.Note, viewModel.Detail.Steps.Single().Title).ShouldBe(("入力したメモ", "入力したステップ"));

        if (usesInput)
        {
            await viewModel.Detail.UseInputCommand.ExecuteAsync(null);
        }
        else
        {
            viewModel.Detail.UseStoredCommand.Execute(null);
        }

        var expected = usesInput ? ("入力したメモ", "入力したステップ") : ("ほかのメモ", "ほかのステップ");
        viewModel.Detail.HasConflict.ShouldBeFalse();
        (viewModel.Detail.Note, viewModel.Detail.Steps.Single().Title).ShouldBe(expected);
        await viewModel.CloseDetailAsync();
        (stored[0].Note, storedSteps.Single().Title).ShouldBe(expected);
    }

    [Fact]
    public async Task 一覧が古いままでも_開き直したら今の内容と比べて案内を出す()
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Note = "入力したメモ";
        Select(1);

        // 変わったことをまだ受け取っていない（一覧の項目は古い）うちに、閉じて開き直す
        saveResult = null;
        stored[0].Note = "ほかのメモ";
        stored[0].Title = "A2";
        await Should.ThrowAsync<UnsavedInputConflictException>(viewModel.CloseDetailAsync);
        Select(0);

        viewModel.Detail!.ConflictText.ShouldBe("ほかのメモ");
        (viewModel.Detail.Title, viewModel.Detail.Note).ShouldBe(("A2", "入力したメモ"));
    }

    [Fact]
    public async Task 開いたままでも_失敗したあとにほかで変わっていたら_同期の前の保存で上書きしない()
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Note = "入力したメモ";
        await Should.ThrowAsync<IOException>(() => detail.SaveNoteCommand.ExecuteAsync(null));

        saveResult = null;
        stored[0].Note = "ほかのメモ";
        await viewModel.SaveDetailChangesAsync();

        stored[0].Note.ShouldBe("ほかのメモ");
        detail.ConflictText.ShouldBe("ほかのメモ");
        detail.Note.ShouldBe("入力したメモ");
    }

    [Fact]
    public async Task 失敗したあとに_ほかで同じ内容になっていたら_選ばずに保存済みにする()
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Note = "同じメモ";
        Select(1);

        stored[0].Note = "同じメモ";
        await viewModel.ReloadAfterSyncAsync();

        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CloseDetailは_いくつもの入力を順に保存している途中で終わらない(bool lastFails)
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Title = "A2";
        detail.Note = "新しいメモ";
        await Should.ThrowAsync<IOException>(() => detail.SaveChangesCommand.ExecuteAsync(null));

        saveResult = null;
        var title = new TaskCompletionSource();
        var note = new TaskCompletionSource();
        nextSaves.Enqueue(title.Task);
        nextSaves.Enqueue(note.Task);
        if (lastFails)
        {
            // もう一度試しても失敗する
            saveResult = Task.FromException(new IOException());
        }

        var closing = viewModel.CloseDetailAsync();
        title.SetResult();
        await Settle();
        closing.IsCompleted.ShouldBeFalse();

        if (lastFails)
        {
            note.SetException(new IOException());
            await Should.ThrowAsync<IOException>(closing);
            viewModel.HasUnsavedInputInClosedDetails.ShouldBeTrue();
        }
        else
        {
            note.SetResult();
            await closing;
            (stored[0].Title, stored[0].Note).ShouldBe(("A2", "新しいメモ"));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ステップの追加中にもう一度追加を押しても_追加を見失わない(bool fails)
    {
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        nextSaves.Enqueue(saving.Task);
        detail.NewStepTitle = "足すステップ";
        var adding = detail.AddStepCommand.ExecuteAsync(null);
        await detail.AddStepCommand.ExecuteAsync(null);

        if (fails)
        {
            Select(1);
            saving.SetException(new IOException());
            await Should.ThrowAsync<IOException>(adding);
            viewModel.HasUnsavedInputInClosedDetails.ShouldBeTrue();
            return;
        }

        var closing = viewModel.CloseDetailAsync();
        await Settle();
        closing.IsCompleted.ShouldBeFalse();
        saving.SetResult();
        await adding;
        await closing;
        storedSteps.Single().Title.ShouldBe("足すステップ");
    }

    [Fact]
    public async Task 続けて足したステップがどれも失敗したら_すべて残り_順に追加欄へ戻る()
    {
        var detail = await OpenFirstAsync();
        await FailToAddAsync(detail, "一", "二", "三");

        detail.NewStepTitle.ShouldBe("一");
        saveResult = null;
        await detail.AddStepCommand.ExecuteAsync(null);
        detail.NewStepTitle.ShouldBe("二");

        await viewModel.CloseDetailAsync();
        storedSteps.Select(s => s.Title).ShouldBe(["一", "二", "三"]);
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
    }

    [Fact]
    public async Task 次を入力している間に前の追加が失敗したら_入力中の文字を変えずに_前の入力も残す()
    {
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        nextSaves.Enqueue(saving.Task);
        detail.NewStepTitle = "一";
        var adding = detail.AddStepCommand.ExecuteAsync(null);
        detail.NewStepTitle = "二の途中";
        saving.SetException(new IOException());
        await Should.ThrowAsync<IOException>(adding);
        detail.NewStepTitle.ShouldBe("二の途中");

        await viewModel.CloseDetailAsync();

        // まだ追加していない「二の途中」は、追加しない
        storedSteps.Single().Title.ShouldBe("一");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 案内が出ている間にタイトルを空にしたら_古いタイトルではなく今の内容にする(bool leavesBoxFirst)
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Title = "入力";
        detail.Steps.Single().Title = "入力したステップ";
        await Should.ThrowAsync<IOException>(() => detail.SaveChangesCommand.ExecuteAsync(null));
        saveResult = null;
        stored[0].Title = "ほかのタイトル";
        storedSteps.Single().Title = "ほかのステップ";
        await viewModel.ReloadAfterExternalChangeAsync();
        detail.HasConflict.ShouldBeTrue();

        detail.Title = "";
        detail.Steps.Single().Title = "";
        if (leavesBoxFirst)
        {
            await detail.SaveTitleCommand.ExecuteAsync(null);
            await detail.SaveStepTitleCommand.ExecuteAsync(detail.Steps.Single());
            detail.HasConflict.ShouldBeFalse();
        }

        await detail.UseInputCommand.ExecuteAsync(null);

        (detail.Title, detail.Steps.Single().Title).ShouldBe(("ほかのタイトル", "ほかのステップ"));
        (stored[0].Title, storedSteps.Single().Title).ShouldBe(("ほかのタイトル", "ほかのステップ"));
    }

    [Fact]
    public async Task 開き直しの読み込みの間に保存が終わっても_表示は古い内容に戻らない()
    {
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        nextSaves.Enqueue(saving.Task);
        detail.Note = "新しいメモ";
        Select(1);
        var reading = new TaskCompletionSource();
        nextRead = reading.Task;
        Select(0);

        saving.SetResult();
        await Settle();
        stored[0].Note.ShouldBe("新しいメモ");
        reading.SetResult();
        await Settle();

        viewModel.Detail!.Note.ShouldBe("新しいメモ");
    }

    [Fact]
    public async Task ステップの追加が終わる前に開き直しても_同じステップは二重に出ない()
    {
        var detail = await OpenFirstAsync();
        var written = new TaskCompletionSource();
        afterStepWritten = written.Task;
        detail.NewStepTitle = "足すステップ";
        var adding = detail.AddStepCommand.ExecuteAsync(null);
        Select(1);
        Select(0);
        await Settle();
        written.SetResult();
        await adding;

        viewModel.Detail!.Steps.Count.ShouldBe(1);
    }

    [Fact]
    public async Task 編集中にほかの変更を受け取ったあと_元の文字に戻しても保存する()
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        detail.Note = "元のメモ!";
        detail.Steps.Single().Title = "元のステップ!";
        stored[0].Note = "ほかのメモ";
        storedSteps.Single().Title = "ほかのステップ";
        await viewModel.ReloadAfterExternalChangeAsync();

        detail.Note = "元のメモ";
        detail.Steps.Single().Title = "元のステップ";
        await detail.SaveChangesCommand.ExecuteAsync(null);

        (stored[0].Note, storedSteps.Single().Title).ShouldBe(("元のメモ", "元のステップ"));
    }

    [Fact]
    public async Task 同じ欄に続けて保存し_最初だけが失敗しても_次の入力を保存する()
    {
        var detail = await OpenFirstAsync();
        var first = new TaskCompletionSource();
        nextSaves.Enqueue(first.Task);
        var saves = new List<Task>();
        foreach (var note in new[] { "X", "Y", "X" })
        {
            detail.Note = note;
            saves.Add(detail.SaveNoteCommand.ExecuteAsync(null));
        }

        first.SetException(new IOException());
        await Should.ThrowAsync<IOException>(saves[0]);
        await Task.WhenAll(saves.Skip(1));
        stored[0].Note.ShouldBe("X");

        detail.Note = "元のメモ";
        await detail.SaveNoteCommand.ExecuteAsync(null);
        stored[0].Note.ShouldBe("元のメモ");
    }

    [Fact]
    public async Task 追加に失敗したステップをもう一度試して失敗しても_順序は変わらない()
    {
        var detail = await OpenFirstAsync();
        await FailToAddAsync(detail, "一", "二", "三");

        await Should.ThrowAsync<IOException>(() => detail.AddStepCommand.ExecuteAsync(null));
        detail.NewStepTitle.ShouldBe("一");
        await Should.ThrowAsync<IOException>(viewModel.CloseDetailAsync);

        saveResult = null;
        await viewModel.CloseDetailAsync();
        storedSteps.Select(s => s.Title).ShouldBe(["一", "二", "三"]);
    }

    [Fact]
    public async Task 追加欄で次を入力しているときに_CloseDetailがもう一度失敗しても_順序は変わらない()
    {
        var detail = await OpenFirstAsync();
        var adding = StartAdding(detail, "一", "二");
        detail.NewStepTitle = "三の途中";
        await FailInOrderAsync(adding);

        await Should.ThrowAsync<IOException>(viewModel.CloseDetailAsync);

        saveResult = null;
        await viewModel.CloseDetailAsync();
        storedSteps.Select(s => s.Title).ShouldBe(["一", "二"]);
    }

    [Fact]
    public async Task もう一度追加している途中に空のまま追加を押しても_順序は変わらない()
    {
        var detail = await OpenFirstAsync();
        await FailToAddAsync(detail, "一", "二", "三");
        var saving = new TaskCompletionSource();
        nextSaves.Enqueue(saving.Task);
        var adding = detail.AddStepCommand.ExecuteAsync(null);

        await detail.AddStepCommand.ExecuteAsync(null);
        detail.NewStepTitle.ShouldBeEmpty();
        saving.SetException(new IOException());
        await Should.ThrowAsync<IOException>(adding);
        detail.NewStepTitle.ShouldBe("一");

        saveResult = null;
        await viewModel.CloseDetailAsync();
        storedSteps.Select(s => s.Title).ShouldBe(["一", "二", "三"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 追加欄に戻った入力を消したら_空のまま追加するか開き直すと_次が戻る(bool reopens)
    {
        var detail = await OpenFirstAsync();
        await FailToAddAsync(detail, "一", "二");
        detail.NewStepTitle = "";

        if (reopens)
        {
            Select(1);
            Select(0);
        }
        else
        {
            await detail.AddStepCommand.ExecuteAsync(null);
        }

        viewModel.Detail!.NewStepTitle.ShouldBe("二");
        saveResult = null;
        await viewModel.CloseDetailAsync();
        storedSteps.Single().Title.ShouldBe("二");
    }

    [Fact]
    public async Task 追加欄に戻った入力を消して_別の文字を入れただけなら_追加しない()
    {
        var detail = await OpenFirstAsync();
        await FailToAddAsync(detail, "一");
        detail.NewStepTitle = "";
        detail.NewStepTitle = "まだ追加していない";

        saveResult = null;
        await viewModel.CloseDetailAsync();

        storedSteps.ShouldBeEmpty();
    }

    [Fact]
    public async Task 失敗したあとに続けて保存しても_自分の保存をほかの変更とみなさない()
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        var step = detail.Steps.Single();
        saveResult = Task.FromException(new IOException());
        step.Title = "一度目";
        await Should.ThrowAsync<IOException>(() => detail.SaveStepTitleCommand.ExecuteAsync(step));

        // 書き込みは終わったが、終わったことがまだ伝わっていない間に、続きを保存する
        saveResult = null;
        var written = new TaskCompletionSource();
        afterStepWritten = written.Task;
        step.Title = "二度目";
        var second = detail.SaveStepTitleCommand.ExecuteAsync(step);
        storedSteps.Single().Title.ShouldBe("二度目");
        step.Title = "三度目";
        var third = detail.SaveStepTitleCommand.ExecuteAsync(step);
        await Settle();
        written.SetResult();
        await Task.WhenAll(second, third);

        detail.HasConflict.ShouldBeFalse();
        storedSteps.Single().Title.ShouldBe("三度目");
    }

    [Fact]
    public async Task 失敗したあとに続けて保存しても_ほかの変更は上書きしない()
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Note = "一度目";
        await Should.ThrowAsync<IOException>(() => detail.SaveNoteCommand.ExecuteAsync(null));

        saveResult = null;
        stored[0].Note = "ほかのメモ";
        var reading = new TaskCompletionSource();
        nextRead = reading.Task;
        detail.Note = "二度目";
        var second = detail.SaveNoteCommand.ExecuteAsync(null);
        detail.Note = "三度目";
        var third = detail.SaveNoteCommand.ExecuteAsync(null);
        reading.SetResult();
        await Should.ThrowAsync<UnsavedInputConflictException>(second);
        await Should.ThrowAsync<UnsavedInputConflictException>(third);

        stored[0].Note.ShouldBe("ほかのメモ");
        (detail.Note, detail.ConflictText).ShouldBe(("三度目", "ほかのメモ"));
    }

    [Fact]
    public async Task 空白だけのメモは_保存すると空になり_CloseDetailは失敗しない()
    {
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        nextSaves.Enqueue(saving.Task);
        detail.Note = "  ";
        var closing = viewModel.CloseDetailAsync();
        saving.SetResult();
        await closing;

        stored[0].Note.ShouldBeNull();
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeFalse();
    }

    [Fact]
    public async Task 終わる前の保存は_入力の途中の内容をすべて保存し_詳細ペインは開いたままにする()
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
        detail.Title = "A2";
        detail.Note = "新しいメモ";
        detail.Steps.Single().Title = "新しいステップ";
        viewModel.TitlesToSaveBeforeExit.ShouldBe(["A"]);

        await viewModel.SaveInputBeforeExitAsync();

        (stored[0].Title, stored[0].Note, storedSteps.Single().Title).ShouldBe(("A2", "新しいメモ", "新しいステップ"));
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
        viewModel.Detail.ShouldBeSameAs(detail);
    }

    [Fact]
    public async Task 終わる前の保存に失敗したら_入力は残り_あとで保存できる()
    {
        var detail = await OpenFirstAsync();
        detail.Note = "新しいメモ";
        saveResult = Task.FromException(new IOException());

        await Should.ThrowAsync<IOException>(viewModel.SaveInputBeforeExitAsync);
        viewModel.TitlesToSaveBeforeExit.ShouldBe(["A"]);
        viewModel.Detail!.Note.ShouldBe("新しいメモ");

        saveResult = null;
        await viewModel.SaveInputBeforeExitAsync();
        stored[0].Note.ShouldBe("新しいメモ");
    }

    [Fact]
    public async Task 終わる前の保存で_1_つが保存できなくても_ほかのタスクの入力は保存する()
    {
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Note = "入力したメモ";
        Select(1);
        saveResult = null;
        stored[0].Note = "ほかのメモ";
        viewModel.Detail!.Note = "B のメモ";

        await Should.ThrowAsync<UnsavedInputConflictException>(viewModel.SaveInputBeforeExitAsync);

        (stored[0].Note, stored[1].Note).ShouldBe(("ほかのメモ", "B のメモ"));
        viewModel.TitlesToSaveBeforeExit.ShouldBe(["A"]);
    }

    [Fact]
    public async Task 終わる前の保存を待つ間に入力した内容も保存する()
    {
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        nextSaves.Enqueue(saving.Task);
        detail.Note = "途中";
        var exiting = viewModel.SaveInputBeforeExitAsync();
        detail.Note = "途中の続き";
        saving.SetResult();

        await exiting;

        stored[0].Note.ShouldBe("途中の続き");
    }

    [Fact]
    public async Task 終わる前の保存は_開いているタスクが削除されていても失敗しない()
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        detail.Note = "新しいメモ";
        detail.Steps.Single().Title = "新しいステップ";
        stored.RemoveAt(0);
        storedSteps.Clear();

        await viewModel.SaveInputBeforeExitAsync();

        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
    }

    [Fact]
    public async Task 終わる前の保存は_追加に失敗したステップも_順に追加する()
    {
        var detail = await OpenFirstAsync();
        await FailToAddAsync(detail, "一", "二");
        saveResult = null;

        await viewModel.SaveInputBeforeExitAsync();

        storedSteps.Select(s => s.Title).ShouldBe(["一", "二"]);
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
    }

    [Fact]
    public async Task 終わる前の保存は_削除されたタスクに_追加に失敗したステップが残っていても失敗しない()
    {
        var detail = await OpenFirstAsync();
        await FailToAddAsync(detail, "一", "二");
        saveResult = null;
        stored.RemoveAt(0);

        await viewModel.SaveInputBeforeExitAsync();

        storedSteps.ShouldBeEmpty();
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 終わる前の保存は_途中のタスクの追加が終わるのを待ち_失敗したらもう一度追加する(bool fails)
    {
        await OpenListAsync(0);
        var (saving, adding) = StartAddingTasks("牛乳").Single();
        viewModel.TitlesToSaveBeforeExit.ShouldBe(["牛乳"]);

        var exiting = viewModel.SaveInputBeforeExitAsync();
        await Settle();
        exiting.IsCompleted.ShouldBeFalse();
        if (fails)
        {
            saving.SetException(new IOException());
            await Should.ThrowAsync<IOException>(adding);
        }
        else
        {
            saving.SetResult();
            await adding;
        }

        await exiting;
        AddedTitles().ShouldBe(["牛乳"]);
        viewModel.NewTaskTitle.ShouldBeEmpty();
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
        viewModel.ActiveTasks.Count(t => t.Title == "牛乳").ShouldBe(1);
    }

    [Fact]
    public async Task 終わる前の保存で_タスクの追加にもう一度失敗したら_知らせて_追加欄に残す()
    {
        await OpenListAsync(0);
        await FailInOrderAsync(StartAddingTasks("一", "二"));
        viewModel.NewTaskTitle.ShouldBe("一");

        await Should.ThrowAsync<IOException>(viewModel.SaveInputBeforeExitAsync);
        viewModel.TitlesToSaveBeforeExit.ShouldBe(["一", "二"]);
        viewModel.UnaddedTaskTitles.ShouldBe(["一", "二"]);
        viewModel.NewTaskTitle.ShouldBe("一");

        saveResult = null;
        await viewModel.SaveInputBeforeExitAsync();
        AddedTitles().ShouldBe(["一", "二"]);
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
    }

    [Fact]
    public async Task 終わる前の保存で_一部のタスクだけ追加できたら_一覧に出し_残りを追加欄に残す()
    {
        await OpenListAsync(0);
        await FailInOrderAsync(StartAddingTasks("一", "二"));
        nextSaves.Enqueue(Task.CompletedTask);

        await Should.ThrowAsync<IOException>(viewModel.SaveInputBeforeExitAsync);

        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["A", "B", "一"]);
        viewModel.TitlesToSaveBeforeExit.ShouldBe(["二"]);
    }

    [Fact]
    public async Task 終わる前の保存は_Enter_を押していないタスクの文字を追加しない()
    {
        await OpenListAsync(0);
        viewModel.NewTaskTitle = "入力の途中";
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
        viewModel.NewTaskTitle = "";

        var adding = StartAddingTasks("牛乳");
        viewModel.NewTaskTitle = "入力の途中";
        await FailInOrderAsync(adding);
        viewModel.NewTaskTitle.ShouldBe("入力の途中");
        viewModel.TitlesToSaveBeforeExit.ShouldBe(["牛乳"]);

        saveResult = null;
        await viewModel.SaveInputBeforeExitAsync();
        AddedTitles().ShouldBe(["牛乳"]);
        viewModel.NewTaskTitle.ShouldBe("入力の途中");
    }

    [Fact]
    public async Task 追加欄に戻ったタスクを消して_別の文字を入れただけなら_終わる前に追加しない()
    {
        await OpenListAsync(0);
        await FailInOrderAsync(StartAddingTasks("牛乳"));
        viewModel.NewTaskTitle = "";
        viewModel.NewTaskTitle = "入力の途中";
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();

        saveResult = null;
        await viewModel.SaveInputBeforeExitAsync();
        AddedTitles().ShouldBeEmpty();
    }

    [Fact]
    public async Task 追加欄に戻ったタスクを消して空のまま_Enter_を押すと_次が戻る()
    {
        await OpenListAsync(0);
        await FailInOrderAsync(StartAddingTasks("一", "二"));
        viewModel.NewTaskTitle = "";

        await viewModel.AddTaskCommand.ExecuteAsync(null);

        viewModel.NewTaskTitle.ShouldBe("二");
    }

    [Theory]
    [InlineData(SmartListKind.MyDay)]
    [InlineData(SmartListKind.Important)]
    [InlineData(SmartListKind.Planned)]
    public async Task 終わる前の保存は_別の一覧に移っていても_Enter_を押したときの追加先に入れる(SmartListKind kind)
    {
        await viewModel.InitializeAsync("タスク");
        viewModel.SelectedNavItem = viewModel.SmartLists.Single(s => s.SmartList == kind);
        await FailInOrderAsync(StartAddingTasks("牛乳"));
        await OpenListAsync(1);
        viewModel.NewTaskTitle = "牛乳を買う";

        saveResult = null;
        await viewModel.SaveInputBeforeExitAsync();

        var today = new DateOnly(2027, 1, 2);
        var added = stored.Single(t => t.Title == "牛乳を買う");
        added.ListId.ShouldBe(storedLists[0].Id);
        (added.MyDayDate == today, added.IsImportant, added.DueDate == today)
            .ShouldBe((kind == SmartListKind.MyDay, kind == SmartListKind.Important, kind == SmartListKind.Planned));
        viewModel.ActiveTasks.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task 終わる前の保存は_追加先のリストが無くなっていたら_既定のリストに入れる(bool deleted, int expectedList)
    {
        await OpenListAsync(1);
        await FailInOrderAsync(StartAddingTasks("牛乳"));
        await OpenListAsync(0);
        var expected = storedLists[expectedList].Id;
        if (deleted)
        {
            storedLists.RemoveAt(1);
        }

        saveResult = null;
        await viewModel.SaveInputBeforeExitAsync();

        stored.Single(t => t.Title == "牛乳").ListId.ShouldBe(expected);
    }

    [Fact]
    public async Task 追加に失敗したタスクは_もう一度_Enter_を押すと_表示しているリストに入る()
    {
        await OpenListAsync(0);
        await FailInOrderAsync(StartAddingTasks("牛乳"));
        await OpenListAsync(1);

        saveResult = null;
        await viewModel.AddTaskCommand.ExecuteAsync(null);

        stored.Single(t => t.Title == "牛乳").ListId.ShouldBe(storedLists[1].Id);
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
    }

    [Fact]
    public async Task タスクの追加を待つ間に_もう一度_Enter_を押しても_2_回追加せず_次の入力も消えない()
    {
        await OpenListAsync(0);
        var (saving, adding) = StartAddingTasks("牛乳").Single();
        await viewModel.AddTaskCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        viewModel.NewTaskTitle = "次のタスク";

        saving.SetResult();
        await adding;

        AddedTitles().ShouldBe(["牛乳"]);
        viewModel.NewTaskTitle.ShouldBe("次のタスク");
    }

    [Fact]
    public async Task タスクの追加を待つ間に別のリストに移ったら_そのリストには出さず_スクロールもしない()
    {
        await OpenListAsync(0);
        var scrolled = false;
        viewModel.TaskAdded += (_, _) => scrolled = true;
        var (saving, adding) = StartAddingTasks("牛乳").Single();
        await OpenListAsync(1);

        saving.SetResult();
        await adding;

        viewModel.ActiveTasks.ShouldBeEmpty();
        scrolled.ShouldBeFalse();
    }

    [Fact]
    public async Task CloseDetailは_追加に失敗したタスクをもう一度追加し_できなければ失敗する()
    {
        await OpenListAsync(0);
        await FailInOrderAsync(StartAddingTasks("牛乳"));
        await Should.ThrowAsync<IOException>(viewModel.CloseDetailAsync);
        viewModel.UnaddedTaskTitles.ShouldBe(["牛乳"]);

        saveResult = null;
        await viewModel.CloseDetailAsync();

        AddedTitles().ShouldBe(["牛乳"]);
    }

    [Fact]
    public async Task タスクの追加を待つ間に追加先のリストが削除されたら_既定のリストに入れる()
    {
        await OpenListAsync(1);
        var adding = StartAddingTasks("一", "二");
        storedLists.RemoveAt(1);
        foreach (var (saving, task) in adding)
        {
            saving.SetResult();
            await task;
        }

        stored.Single(t => t.Title == "二").ListId.ShouldBe(storedLists[0].Id);
        viewModel.ActiveTasks.ShouldNotContain(t => t.Title == "二");
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
    }

    [Fact]
    public async Task タスクを書き込んだあとに一覧を読み込み直しても_2_つ出さない()
    {
        await OpenListAsync(0);
        var written = new TaskCompletionSource();
        afterTaskWritten = () => written.Task;
        viewModel.NewTaskTitle = "牛乳";
        var adding = viewModel.AddTaskCommand.ExecuteAsync(null);
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.ActiveTasks.Count(t => t.Title == "牛乳").ShouldBe(1);

        written.SetResult();
        await adding;

        viewModel.ActiveTasks.Count(t => t.Title == "牛乳").ShouldBe(1);
    }

    [Fact]
    public async Task 続けて追加したタスクの一部が失敗したら_途中のものも知らせ_すべて終わってから追加欄に戻す()
    {
        await OpenListAsync(0);
        var adding = StartAddingTasks("一", "二");

        await FailInOrderAsync(adding[..1]);
        viewModel.UnaddedTaskTitles.ShouldBe(["一", "二"]);
        viewModel.NewTaskTitle.ShouldBeEmpty();

        await FailInOrderAsync(adding[1..]);
        viewModel.UnaddedTaskTitles.ShouldBe(["一", "二"]);
        viewModel.NewTaskTitle.ShouldBe("一");
    }

    [Fact]
    public async Task CloseDetailの終わりに別のタスクの追加が始まったら_成功したことにしない()
    {
        await OpenListAsync(0);
        await FailInOrderAsync(StartAddingTasks("一"));
        saveResult = null;

        // 書き込んだあとの、一覧の読み込み直しを待たせる
        var reading = new TaskCompletionSource();
        afterTaskWritten = () =>
        {
            nextListRead = reading.Task;
            return Task.CompletedTask;
        };
        var closing = viewModel.CloseDetailAsync();
        await Settle();
        AddedTitles().ShouldBe(["一"]);
        closing.IsCompleted.ShouldBeFalse();

        var (saving, adding) = StartAddingTasks("二").Single();
        reading.SetResult();
        await Should.ThrowAsync<InvalidOperationException>(closing);

        saving.SetResult();
        await adding;
        AddedTitles().ShouldBe(["一", "二"]);
    }

    // ---- 終わる前に、入力のほかの変更を待つ（SaveBeforeExit） ----

    [Fact]
    public async Task 終わる前に_進行中の変更が終わるのを待つ()
    {
        await OpenListAsync(0);
        saver.IsNeeded.ShouldBeFalse();
        var saving = StartMarkingImportant(out var marking);
        saver.IsNeeded.ShouldBeTrue();

        saver.BeginHolding();
        var exiting = saver.SaveAsync();
        await Settle();
        exiting.IsCompleted.ShouldBeFalse();
        saving.SetResult();
        await exiting;
        saver.EndHolding();
        await marking;

        stored[0].IsImportant.ShouldBeTrue();
        (saver.IsNeeded, saver.HasHeldFailure, saver.FailedOperation).ShouldBe((false, false, null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 終わる前に失敗したもののうち_もう一度保存できた入力は知らせず_ほかの操作だけを知らせる(bool isInput)
    {
        await OpenListAsync(0);
        TaskCompletionSource saving;
        Task running;
        if (isInput)
        {
            (saving, running) = StartAddingTasks("牛乳").Single();
        }
        else
        {
            saving = StartMarkingImportant(out running);
        }

        saver.BeginHolding();
        var reporting = ReportFailureAsync(running);
        var exiting = saver.SaveAsync();
        saving.SetException(new IOException());
        await exiting;
        saver.EndHolding();

        (await reporting).ShouldBeTrue();
        saver.HasHeldFailure.ShouldBeTrue();
        saver.TakeFailedOperation().ShouldBe(isInput ? null : OperationErrorKind.Storage);
        saver.TakeFailedOperation().ShouldBeNull();
        AddedTitles().ShouldBe(isInput ? ["牛乳"] : []);
    }

    [Fact]
    public async Task 終わる前に_入力を保存できなくても_ほかの操作の失敗を受け取ってから例外にする()
    {
        await OpenListAsync(0);
        viewModel.SelectedTask = viewModel.ActiveTasks[1];
        viewModel.Detail!.Note = "新しいメモ";
        saveResult = Task.FromException(new IOException());
        var saving = StartMarkingImportant(out var marking);

        saver.BeginHolding();
        var reporting = ReportFailureAsync(marking);
        var exiting = saver.SaveAsync();
        saving.SetException(new IOException());
        await Should.ThrowAsync<IOException>(exiting);

        saver.FailedOperation.ShouldBe(OperationErrorKind.Storage);
        viewModel.TitlesToSaveBeforeExit.ShouldBe(["B"]);
        (await reporting).ShouldBeTrue();
    }

    [Fact]
    public async Task 終わる前に_入力の保存が先に失敗しても_続いている操作が終わるまで待つ()
    {
        await OpenListAsync(0);
        viewModel.SelectedTask = viewModel.ActiveTasks[1];
        viewModel.Detail!.Note = "新しいメモ";
        var savingNote = new TaskCompletionSource();
        nextSaves.Enqueue(savingNote.Task);
        var exiting = saver.SaveAsync();
        await Settle();
        var marking = StartMarkingImportant(out var marked);

        savingNote.SetException(new IOException());
        await Settle();
        await Settle();
        exiting.IsCompleted.ShouldBeFalse();

        marking.SetResult();
        await Should.ThrowAsync<IOException>(exiting);
        await marked;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 再起動や読み込みの前は_ほかの操作に失敗したら中止し_もう一度保存できた入力だけなら進む(bool isInput)
    {
        await OpenListAsync(0);
        TaskCompletionSource saving;
        Task running;
        if (isInput)
        {
            (saving, running) = StartAddingTasks("牛乳").Single();
        }
        else
        {
            saving = StartMarkingImportant(out running);
        }

        var reporting = ReportFailureAsync(running);
        var closing = saver.CloseDetailAsync();
        saving.SetException(new IOException());
        if (isInput)
        {
            await closing;
        }
        else
        {
            await Should.ThrowAsync<InvalidOperationException>(closing);
        }

        (await reporting).ShouldBeTrue();

        // 終わったあとの失敗は、すぐに知らせる
        saver.TryHold(new IOException(), OperationErrorKind.Storage).ShouldBeFalse();

        // 前に預かった失敗で、次が中止されない
        await saver.CloseDetailAsync();
        saver.HasHeldFailure.ShouldBeFalse();
    }

    [Fact]
    public void 保存する先が無くなった入力の失敗は_入力を捨てるので知らせる()
    {
        var error = new KeyNotFoundException();
        OperationError.MarkAsInput(error);
        saver.BeginHolding();

        saver.TryHold(error, OperationErrorKind.NotFound).ShouldBeTrue();

        saver.FailedOperation.ShouldBe(OperationErrorKind.NotFound);
    }

    [Fact]
    public async Task 入力の保存の失敗には_どの欄でも印を付ける()
    {
        AddStoredStep();
        var detail = await OpenFirstAsync();
        saveResult = Task.FromException(new IOException());
        detail.Title = "A2";
        await ShouldBeInputAsync(() => detail.SaveTitleCommand.ExecuteAsync(null));
        detail.Note = "新しいメモ";
        await ShouldBeInputAsync(() => detail.SaveNoteCommand.ExecuteAsync(null));
        detail.Steps.Single().Title = "新しいステップ";
        await ShouldBeInputAsync(() => detail.SaveStepTitleCommand.ExecuteAsync(detail.Steps.Single()));
        detail.NewStepTitle = "足すステップ";
        await ShouldBeInputAsync(() => detail.AddStepCommand.ExecuteAsync(null));

        async Task ShouldBeInputAsync(Func<Task> save)
        {
            saveResult = Task.FromException(new IOException());
            OperationError.IsInput(await Should.ThrowAsync<IOException>(save)).ShouldBeTrue();
        }
    }

    [Fact]
    public Task 終わる前に待つ時間は_続けて追加した数によらず_全部合わせて上限まで() => ScreenContext.RunAsync(async _ =>
    {
        await OpenListAsync(0);
        dataLock.IsBusy = true;
        var adding = AddAtOnce("1", "2", "3", "4");

        var started = Stopwatch.GetTimestamp();
        await Should.ThrowAsync<DataLockTimeoutException>(() => saver.SaveAsync(TestLock.Timeout));

        // 1 つずつ上限まで待つと、5 回分かかる
        Stopwatch.GetElapsedTime(started).ShouldBeLessThan(TestLock.Timeout * 3);
        await ShouldAllTimeOutAsync(adding);

        viewModel.TitlesToSaveBeforeExit.ShouldBe(["1", "2", "3", "4"]);
        dataLock.IsBusy = false;
        await saver.SaveAsync();
        AddedTitles().ShouldBe(["1", "2", "3", "4"]);
    });

    [Fact]
    public Task 続けて追加したタスクの失敗が逆の順に届いても_Enter_を押した順に残す() => ScreenContext.RunAsync(async screen =>
    {
        await OpenListAsync(0);
        var busy = dataLock.FailWhenReleased();
        screen.ReverseNext(4);
        var adding = AddAtOnce("1", "2", "3", "4");
        viewModel.UnaddedTaskTitles.ShouldBe(["1", "2", "3", "4"]);
        busy.SetResult();
        await ShouldAllTimeOutAsync(adding);

        viewModel.NewTaskTitle.ShouldBe("1");
        viewModel.UnaddedTaskTitles.ShouldBe(["1", "2", "3", "4"]);

        // 追加欄から、もう一度追加している間も、順序は変わらない
        dataLock.IsBusy = false;
        var saving = new TaskCompletionSource();
        nextSaves.Enqueue(saving.Task);
        var retrying = viewModel.AddTaskCommand.ExecuteAsync(null);
        viewModel.UnaddedTaskTitles.ShouldBe(["1", "2", "3", "4"]);
        saving.SetException(new IOException());
        await Should.ThrowAsync<IOException>(retrying);
        viewModel.UnaddedTaskTitles.ShouldBe(["1", "2", "3", "4"]);

        await saver.SaveAsync();
        AddedTitles().ShouldBe(["1", "2", "3", "4"]);
    });

    [Fact]
    public Task 続けて追加したステップの失敗が逆の順に届いても_Enter_を押した順に残す() => ScreenContext.RunAsync(async screen =>
    {
        var detail = await OpenFirstAsync();
        var busy = dataLock.FailWhenReleased();
        screen.ReverseNext(4);
        List<Task> adding = [.. new[] { "1", "2", "3", "4" }.Select(title =>
        {
            detail.NewStepTitle = title;
            return detail.AddStepCommand.ExecuteAsync(null);
        })];
        busy.SetResult();
        await ShouldAllTimeOutAsync(adding);

        detail.NewStepTitle.ShouldBe("1");
        dataLock.IsBusy = false;
        await saver.SaveAsync();
        storedSteps.Select(s => s.Title).ShouldBe(["1", "2", "3", "4"]);
    });

    [Fact]
    public async Task 保存していない文字だけが残っていても_終わる前の保存が要る()
    {
        await OpenListAsync(0);
        viewModel.SelectedTask = viewModel.ActiveTasks[1];
        saver.IsNeeded.ShouldBeFalse();

        viewModel.Detail!.Note = "新しいメモ";
        saver.IsNeeded.ShouldBeTrue();

        await saver.SaveAsync();
        saver.IsNeeded.ShouldBeFalse();
        stored[1].Note.ShouldBe("新しいメモ");
    }

    [Fact]
    public async Task 終わる前に_待つ間に入力した文字も保存する()
    {
        await OpenListAsync(0);
        viewModel.SelectedTask = viewModel.ActiveTasks[1];
        var saving = StartMarkingImportant(out var marking);
        var exiting = saver.SaveAsync();
        await Settle();

        viewModel.Detail!.Note = "待つ間のメモ";
        saving.SetResult();
        await exiting;
        await marking;

        stored[1].Note.ShouldBe("待つ間のメモ");
    }

    [Fact]
    public async Task 終わる前に_最後に始めた操作も_終わるまで待つ()
    {
        await OpenListAsync(0);
        TaskCompletionSource? saving = null;
        var marking = Task.CompletedTask;
        var exiting = new SaveBeforeExit(viewModel, taskService, () =>
        {
            // 進行中の変更が終わったあとの、例外が届くのを待つ間に始める
            saving ??= StartMarkingImportant(out marking);
            return Task.CompletedTask;
        }).SaveAsync();
        await Settle();
        exiting.IsCompleted.ShouldBeFalse();

        saving!.SetResult();
        await exiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await marking;
        stored[0].IsImportant.ShouldBeTrue();
    }

    [Fact]
    public void 失敗を預かるのが重なっても_預かったものは消えず_すべて終わるまで預かる()
    {
        saver.BeginHolding();
        saver.TryHold(new IOException(), OperationErrorKind.Storage).ShouldBeTrue();

        saver.BeginHolding();
        saver.FailedOperation.ShouldBe(OperationErrorKind.Storage);
        saver.EndHolding();
        saver.TryHold(new IOException(), OperationErrorKind.Storage).ShouldBeTrue();

        saver.EndHolding();
        saver.TryHold(new IOException(), OperationErrorKind.Storage).ShouldBeFalse();
    }

    [Fact]
    public async Task 待つ時間の上限は_終わる前の保存の間だけ決める()
    {
        await OpenListAsync(0);
        await AddWaitAsync(() => viewModel.AddTaskCommand.ExecuteAsync(null), fails: false);
        dataLock.Waits[^1].ShouldBeNull();

        await AddWaitAsync(() => saver.SaveAsync(), fails: true);
        dataLock.Waits[^1]!.Value.ShouldBeInRange(TimeSpan.FromSeconds(1), SaveBeforeExit.WaitLimit);

        await AddWaitAsync(saver.CloseDetailAsync, fails: true);
        dataLock.Waits[^1]!.Value.ShouldBeInRange(TimeSpan.FromSeconds(1), SaveBeforeExit.WaitLimit);

        await AddWaitAsync(() => viewModel.AddTaskCommand.ExecuteAsync(null), fails: false);
        dataLock.Waits[^1].ShouldBeNull();

        async Task AddWaitAsync(Func<Task> save, bool fails)
        {
            viewModel.NewTaskTitle = "牛乳";
            if (fails)
            {
                nextSaves.Enqueue(Task.FromException(new IOException()));
                await Should.ThrowAsync<IOException>(() => viewModel.AddTaskCommand.ExecuteAsync(null));
            }

            await save();
        }
    }

    [Fact]
    public void 閉じる前の保存の間にもう一度起動されたら_閉じるのをやめ_次に閉じるときには残らない()
    {
        saver.RequestStay();
        saver.IsStayRequested.ShouldBeFalse();

        saver.BeginHolding();
        saver.IsStayRequested.ShouldBeFalse();
        saver.RequestStay();
        saver.EndHolding();
        saver.IsStayRequested.ShouldBeTrue();

        saver.BeginHolding();
        saver.IsStayRequested.ShouldBeFalse();
    }

    // ---- 一覧の読み込みと、変更が重なる ----

    [Fact]
    public async Task 一覧を読んでいる間に保存が終わっても_一覧と_開き直した詳細に古い内容を出さない()
    {
        await OpenListAsync(0);
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        var reading = new TaskCompletionSource();
        nextListRead = reading.Task;
        var reloading = viewModel.ReloadTasksCommand.ExecuteAsync(null);

        viewModel.Detail!.Title = "A2";
        viewModel.Detail.Note = "新しいメモ";
        await viewModel.Detail.SaveChangesCommand.ExecuteAsync(null);
        reading.SetResult();
        await reloading;

        viewModel.ActiveTasks[0].Title.ShouldBe("A2");
        viewModel.SelectedTask = null;
        viewModel.SelectedTask = viewModel.ActiveTasks[0];
        (viewModel.Detail!.Title, viewModel.Detail.Note).ShouldBe(("A2", "新しいメモ"));
    }

    [Fact]
    public async Task 一覧を読んでいる間に追加が終わっても_追加したタスクが一覧に残る()
    {
        await OpenListAsync(0);
        var reading = new TaskCompletionSource();
        nextListRead = reading.Task;
        var reloading = viewModel.ReloadTasksCommand.ExecuteAsync(null);

        viewModel.NewTaskTitle = "牛乳";
        await viewModel.AddTaskCommand.ExecuteAsync(null);
        reading.SetResult();
        await reloading;

        viewModel.ActiveTasks.Select(t => t.Title).ShouldBe(["A", "B", "牛乳"]);
    }

    [Fact]
    public async Task 一覧を読み直している間に別のリストに移ったら_前のリストの結果は捨てる()
    {
        await OpenListAsync(0);
        var reading = new TaskCompletionSource();
        nextListRead = reading.Task;
        var reloading = viewModel.ReloadTasksCommand.ExecuteAsync(null);
        viewModel.NewTaskTitle = "牛乳";
        await viewModel.AddTaskCommand.ExecuteAsync(null);
        await OpenListAsync(1);

        reading.SetResult();
        await reloading;

        viewModel.ActiveTasks.ShouldBeEmpty();
    }

    /// <summary>1 つ目のタスクを重要にし始める。</summary>
    private TaskCompletionSource StartMarkingImportant(out Task marking)
    {
        var saving = new TaskCompletionSource();
        nextSaves.Enqueue(saving.Task);
        marking = viewModel.ToggleImportantCommand.ExecuteAsync(viewModel.ActiveTasks[0]);
        return saving;
    }

    /// <summary>画面と同じように、操作の失敗を届ける。</summary>
    /// <returns>預かったか。</returns>
    private async Task<bool> ReportFailureAsync(Task operation)
    {
        var error = await Should.ThrowAsync<Exception>(operation);
        return saver.TryHold(error, OperationError.Classify(error)!.Value);
    }

    /// <summary>リストを表示する（初めてなら、初期化もする）。</summary>
    private async Task OpenListAsync(int index)
    {
        if (viewModel.Lists.Count == 0)
        {
            await viewModel.InitializeAsync("タスク");
        }

        viewModel.SelectedNavItem = viewModel.Lists[index];
        await viewModel.ReloadTasksCommand.ExecuteAsync(null);
    }

    private IEnumerable<string> AddedTitles() => stored.Skip(2).Select(t => t.Title);

    private List<(TaskCompletionSource Saving, Task Adding)> StartAddingTasks(params string[] titles)
    {
        var adding = new List<(TaskCompletionSource, Task)>();
        foreach (var title in titles)
        {
            var saving = new TaskCompletionSource();
            nextSaves.Enqueue(saving.Task);
            viewModel.NewTaskTitle = title;
            adding.Add((saving, viewModel.AddTaskCommand.ExecuteAsync(null)));
        }

        return adding;
    }

    /// <summary>続けて足したステップを、どれも失敗させる。このあとの保存も失敗する。</summary>
    private async Task FailToAddAsync(TaskDetailViewModel detail, params string[] titles) =>
        await FailInOrderAsync(StartAdding(detail, titles));

    private List<(TaskCompletionSource Saving, Task Adding)> StartAdding(TaskDetailViewModel detail, params string[] titles)
    {
        var adding = new List<(TaskCompletionSource, Task)>();
        foreach (var title in titles)
        {
            var saving = new TaskCompletionSource();
            nextSaves.Enqueue(saving.Task);
            detail.NewStepTitle = title;
            adding.Add((saving, detail.AddStepCommand.ExecuteAsync(null)));
        }

        return adding;
    }

    /// <summary>終わるのを待たずに、続けて追加する。</summary>
    private List<Task> AddAtOnce(params string[] titles) =>
        [.. titles.Select(title =>
        {
            viewModel.NewTaskTitle = title;
            return viewModel.AddTaskCommand.ExecuteAsync(null);
        })];

    private static async Task ShouldAllTimeOutAsync(List<Task> operations)
    {
        foreach (var operation in operations)
        {
            await Should.ThrowAsync<DataLockTimeoutException>(operation);
        }
    }

    /// <summary>1 つずつ順に失敗させる（まとめて失敗させると、続きが別々のスレッドで同時に動き、順序が決まらない）。</summary>
    private async Task FailInOrderAsync(List<(TaskCompletionSource Saving, Task Adding)> all)
    {
        saveResult = Task.FromException(new IOException());
        foreach (var (saving, adding) in all)
        {
            saving.SetException(new IOException());
            await Should.ThrowAsync<IOException>(adding);
        }
    }

    private Task NextSave() => nextSaves.TryDequeue(out var next) ? next : saveResult ?? Task.CompletedTask;

    /// <summary>進められる処理を、すべて進める。</summary>
    private static Task Settle() => Task.Delay(100, TestContext.Current.CancellationToken);

    private TaskStep AddStoredStep()
    {
        var step = new TaskStep { TaskId = stored[0].Id, Title = "元のステップ", SortKey = "V" };
        storedSteps.Add(step);
        return step;
    }

    // ---- 打つのが止まったときの自動の保存 ----

    [Fact]
    public async Task 打つのが止まったら_カーソルがあるままでも保存する()
    {
        var detail = await OpenFirstAsync();
        var step = await AddStepAsync(detail);

        detail.Title = "新しい名前 ";
        detail.Note = "新しいメモ\r続き";
        step.Title = "新しいステップ ";
        time.Advance(TaskDetailViewModel.AutoSaveDelay);

        stored[0].Title.ShouldBe("新しい名前");
        stored[0].Note.ShouldBe("新しいメモ\n続き");
        storedSteps.Single().Title.ShouldBe("新しいステップ");
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();

        // 入力の途中なので、表示は変えない
        detail.Title.ShouldBe("新しい名前 ");
        detail.Note.ShouldBe("新しいメモ\r続き");
        step.Title.ShouldBe("新しいステップ ");
    }

    [Fact]
    public async Task 打っている間は保存せず_止まってから待ち直す()
    {
        var detail = await OpenFirstAsync();
        detail.Note = "新";
        time.Advance(TaskDetailViewModel.AutoSaveDelay / 2);
        detail.Note = "新しい";
        time.Advance(TaskDetailViewModel.AutoSaveDelay / 2);

        stored[0].Note.ShouldBe("元のメモ");

        time.Advance(TaskDetailViewModel.AutoSaveDelay / 2);
        stored[0].Note.ShouldBe("新しい");
    }

    [Fact]
    public async Task 開いただけや空のタイトルでは_自動で保存しない()
    {
        var detail = await OpenFirstAsync();
        var step = await AddStepAsync(detail);
        dataLock.Waits.Clear();

        detail.Title = " ";
        step.Title = "";
        time.Advance(TaskDetailViewModel.AutoSaveDelay);

        dataLock.Waits.ShouldBeEmpty();
        detail.Title.ShouldBe(" ");
        step.Title.ShouldBe("");
    }

    [Fact]
    public async Task 自動の保存に失敗しても知らせず_編集を終えたときにもう一度保存する()
    {
        var detail = await OpenFirstAsync();
        nextSaves.Enqueue(Task.FromException(new IOException()));
        detail.Note = "新しいメモ";
        time.Advance(TaskDetailViewModel.AutoSaveDelay);

        posted.First.IsCompleted.ShouldBeFalse();
        viewModel.TitlesToSaveBeforeExit.ShouldNotBeEmpty();

        await detail.SaveNoteCommand.ExecuteAsync(null);
        stored[0].Note.ShouldBe("新しいメモ");
        viewModel.TitlesToSaveBeforeExit.ShouldBeEmpty();
    }

    [Fact]
    public async Task 自動の保存の途中で編集を終えたら_失敗を知らせる()
    {
        var detail = await OpenFirstAsync();
        var saving = new TaskCompletionSource();
        nextSaves.Enqueue(saving.Task);
        detail.Note = "新しいメモ";
        time.Advance(TaskDetailViewModel.AutoSaveDelay);

        // 同じ文字を保存している途中なので、こちらは何もせずに終わる
        await detail.SaveNoteCommand.ExecuteAsync(null);
        saving.SetException(new IOException());

        (await posted.First.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).ShouldBeOfType<IOException>();
        viewModel.TitlesToSaveBeforeExit.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task 自動の保存に失敗している間に同じ所が変わったら_上書きせずに選んでもらう()
    {
        var detail = await OpenFirstAsync();
        nextSaves.Enqueue(Task.FromException(new IOException()));
        detail.Note = "新しい";
        time.Advance(TaskDetailViewModel.AutoSaveDelay);
        stored[0].Note = "ほかの端末のメモ";

        detail.Note = "新しいメモ";
        time.Advance(TaskDetailViewModel.AutoSaveDelay);

        stored[0].Note.ShouldBe("ほかの端末のメモ");
        detail.ConflictText.ShouldBe("ほかの端末のメモ");
        posted.First.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task 詳細ペインを閉じたら_予約した自動の保存は行わない()
    {
        var detail = await OpenFirstAsync();
        detail.Note = "新しいメモ";
        Select(1);
        stored[0].Note.ShouldBe("新しいメモ");
        stored[0].Note = "ほかの端末のメモ";

        time.Advance(TaskDetailViewModel.AutoSaveDelay);

        stored[0].Note.ShouldBe("ほかの端末のメモ");
    }

    private static async Task<TaskStepViewModel> AddStepAsync(TaskDetailViewModel detail)
    {
        detail.NewStepTitle = "ステップ";
        await detail.AddStepCommand.ExecuteAsync(null);
        return detail.Steps.Single();
    }

    private async Task<TaskDetailViewModel> OpenFirstAsync()
    {
        await viewModel.InitializeAsync("タスク");
        await viewModel.ShowTaskAsync(stored[0].Id);
        return viewModel.Detail!;
    }

    private void Select(int index) =>
        viewModel.SelectedTask = viewModel.ActiveTasks.Single(t => t.Id == stored[index].Id);

    private static TaskItem Copy(TaskItem t) =>
        new()
        {
            Id = t.Id,
            ListId = t.ListId,
            Title = t.Title,
            Note = t.Note,
            IsImportant = t.IsImportant,
            DueDate = t.DueDate,
            MyDayDate = t.MyDayDate,
            SortKey = t.SortKey,
            UpdatedAt = t.UpdatedAt,
        };

    private static TaskStep Copy(TaskStep s) => new() { Id = s.Id, TaskId = s.TaskId, Title = s.Title, SortKey = s.SortKey };

    /// <summary>ほかのプロセスが使っているときは、上限まで待って失敗するロック。</summary>
    private sealed class TestLock : IDataLock
    {
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

        public bool IsBusy { get; set; }

        public List<TimeSpan?> Waits { get; } = [];

        private TaskCompletionSource? failing;

        /// <summary>ほかのプロセスが使っていることにし、返したものを終わらせると失敗する（続けて始めた操作を、そろえてから失敗させるとき）。</summary>
        public TaskCompletionSource FailWhenReleased()
        {
            IsBusy = true;
            return failing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public async Task<IDisposable> AcquireAsync(CancellationToken ct = default, TimeSpan? maxWait = null)
        {
            Waits.Add(maxWait);
            if (IsBusy)
            {
                var limit = maxWait < Timeout ? maxWait.Value : Timeout;
                await (failing?.Task ?? Task.Delay(limit, ct)).ConfigureAwait(false);
                throw new DataLockTimeoutException(limit);
            }

            return Substitute.For<IDisposable>();
        }
    }

    /// <summary>送られた処理をその場で行い、例外を受ける。</summary>
    private sealed class PostedExceptions : SynchronizationContext
    {
        private readonly TaskCompletionSource<Exception> first = new();

        /// <summary>最初に受けた例外。</summary>
        public Task<Exception> First => first.Task;

        public override void Post(SendOrPostCallback d, object? state)
        {
            // 続きも、このコンテキストで行わせる（外れると、async void の例外でテストのプロセスが終わる）
            var previous = Current;
            SetSynchronizationContext(this);
            try
            {
                d(state);
            }
            catch (Exception ex)
            {
                first.TrySetResult(ex);
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }
    }
}
