using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

/// <summary>詳細ペインを閉じたあとに保存に失敗しても、入力した文字が消えないこと。</summary>
public sealed class UnsavedInputTests : IDisposable
{
    private readonly ITaskStepRepository steps = Substitute.For<ITaskStepRepository>();
    private readonly SynchronizationContext? originalContext = SynchronizationContext.Current;
    private readonly PostedExceptions posted = new();
    private readonly List<TaskItem> stored;
    private readonly MainViewModel viewModel;

    /// <summary>タスクとステップの保存の結果（null なら成功）。完了していなければ、終わるまで保存の途中になる。</summary>
    private Task? saveResult;

    public UnsavedInputTests()
    {
        // コマンドの Execute の例外は async void から投げ直される。画面と同じように、同期コンテキストで受ける
        SynchronizationContext.SetSynchronizationContext(posted);

        var clock = Substitute.For<IClock>();
        clock.Today.Returns(new DateOnly(2027, 1, 2));
        clock.UtcNow.Returns(new DateTimeOffset(2027, 1, 2, 3, 0, 0, TimeSpan.Zero));
        var list = new TaskList { Name = "タスク", IsDefault = true, SortKey = "V" };
        stored =
        [
            new TaskItem { ListId = list.Id, Title = "A", Note = "元のメモ", SortKey = "V" },
            new TaskItem { ListId = list.Id, Title = "B", SortKey = "W" },
        ];

        var lists = Substitute.For<ITaskListRepository>();
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([list]);
        var items = Substitute.For<ITaskItemRepository>();
        items.GetSmartListAsync(Arg.Any<SmartListKind>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        items.GetByListAsync(list.Id, Arg.Any<CancellationToken>()).Returns(_ => stored.Select(Copy).ToList());
        items.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c => Copy(stored.Single(t => t.Id == c.Arg<Guid>())));
        items.UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>()).Returns(async c =>
        {
            var item = Copy(c.Arg<TaskItem>());
            await (saveResult ?? Task.CompletedTask);
            stored[stored.FindIndex(t => t.Id == item.Id)] = item;
        });
        steps.GetByTaskAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);

        var taskService = new TaskService(lists, items, steps, Substitute.For<IReminderScheduler>(), clock);
        viewModel = new MainViewModel(
            lists, items, steps, taskService, Substitute.For<IAppSettings>(), Substitute.For<ISoundEffects>(), clock);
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
    public async Task ステップのタイトルを保存できなかったときも_開き直すと入力が残っている()
    {
        var step = new TaskStep { TaskId = stored[0].Id, Title = "元のステップ", SortKey = "V" };
        steps.GetByTaskAsync(stored[0].Id, Arg.Any<CancellationToken>()).Returns([step]);
        steps.GetAsync(step.Id, Arg.Any<CancellationToken>()).Returns(step);
        steps.UpsertAsync(Arg.Any<TaskStep>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new IOException()));
        var detail = await OpenFirstAsync();
        var edited = detail.Steps.Single();
        edited.Title = "新しいステップ";
        await Should.ThrowAsync<IOException>(() => detail.SaveStepTitleCommand.ExecuteAsync(edited));

        Select(1);
        viewModel.HasUnsavedInputInClosedDetails.ShouldBeTrue();
        Select(0);

        viewModel.Detail!.Steps.Single().Title.ShouldBe("新しいステップ");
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
        new() { Id = t.Id, ListId = t.ListId, Title = t.Title, Note = t.Note, SortKey = t.SortKey, UpdatedAt = t.UpdatedAt };

    /// <summary>送られた処理をその場で行い、例外を受ける。</summary>
    private sealed class PostedExceptions : SynchronizationContext
    {
        private readonly TaskCompletionSource<Exception> first = new();

        /// <summary>最初に受けた例外。</summary>
        public Task<Exception> First => first.Task;

        public override void Post(SendOrPostCallback d, object? state)
        {
            try
            {
                d(state);
            }
            catch (Exception ex)
            {
                first.TrySetResult(ex);
            }
        }
    }
}
