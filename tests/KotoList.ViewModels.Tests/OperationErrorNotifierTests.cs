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
        var notifying = notifier.NotifyAsync(OperationErrorKind.Busy);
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
