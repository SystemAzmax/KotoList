namespace KotoList.ViewModels.Tests;

public sealed class OperationErrorNotifierTests
{
    private readonly List<OperationErrorKind> shown = [];
    private readonly Queue<TaskCompletionSource> open = [];
    private readonly OperationErrorNotifier notifier;

    public OperationErrorNotifierTests() => notifier = new OperationErrorNotifier(kind =>
    {
        shown.Add(kind);
        var dialog = new TaskCompletionSource();
        open.Enqueue(dialog);
        return dialog.Task;
    });

    [Fact]
    public async Task 知らせている間の失敗は_閉じたあとに_種類ごとに_1_回ずつ知らせる()
    {
        notifier.IsShowing.ShouldBeFalse();
        var notifying = notifier.NotifyAsync(OperationErrorKind.Busy);
        notifier.IsShowing.ShouldBeTrue();
        await notifier.NotifyAsync(OperationErrorKind.Busy);
        await notifier.NotifyAsync(OperationErrorKind.Storage);
        await notifier.NotifyAsync(OperationErrorKind.Busy);
        shown.ShouldBe([OperationErrorKind.Busy]);

        open.Dequeue().SetResult();
        shown.ShouldBe([OperationErrorKind.Busy, OperationErrorKind.Busy]);
        open.Dequeue().SetResult();
        shown.ShouldBe([OperationErrorKind.Busy, OperationErrorKind.Busy, OperationErrorKind.Storage]);
        open.Dequeue().SetResult();

        await notifying.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        shown.Count.ShouldBe(3);
        notifier.IsShowing.ShouldBeFalse();
    }

    [Fact]
    public async Task 知らせるたびに入力の保存に失敗しても_知らせは_1_回で終わる()
    {
        var count = 0;
        OperationErrorNotifier? saving = null;
        saving = new OperationErrorNotifier(async _ =>
        {
            // 知らせる前に始めていた保存が、知らせている間に失敗する
            if (++count < 10)
            {
                await saving!.NotifyAsync(OperationErrorKind.Storage, keepsInput: true);
            }
        });

        await saving.NotifyAsync(OperationErrorKind.Storage, keepsInput: true);
        count.ShouldBe(1);

        // 知らせ終わっていれば、次の失敗は知らせる
        await saving.NotifyAsync(OperationErrorKind.Storage, keepsInput: true);
        count.ShouldBe(2);
    }

    [Fact]
    public void 入力が残るのは_入力の保存の失敗で_保存する先があるときだけ()
    {
        var input = new IOException();
        OperationError.MarkAsInput(input);

        OperationError.KeepsInput(input, OperationErrorKind.Storage).ShouldBeTrue();
        OperationError.KeepsInput(input, OperationErrorKind.NotFound).ShouldBeFalse();
        OperationError.KeepsInput(new IOException(), OperationErrorKind.Storage).ShouldBeFalse();
    }

    [Fact]
    public async Task 知らせ終わったあとや_知らせるのに失敗したあとの失敗も知らせる()
    {
        var first = notifier.NotifyAsync(OperationErrorKind.Busy);
        open.Dequeue().SetResult();
        await first;

        var second = notifier.NotifyAsync(OperationErrorKind.Busy);
        open.Dequeue().SetException(new InvalidOperationException());
        await Should.ThrowAsync<InvalidOperationException>(second);

        _ = notifier.NotifyAsync(OperationErrorKind.Busy);
        shown.Count.ShouldBe(3);
    }
}
