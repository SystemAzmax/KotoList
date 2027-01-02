using System.Collections.Concurrent;

namespace KotoList.ViewModels.Tests;

/// <summary>送られた処理を、<see cref="Run"/> を呼んだスレッドで順に行う。</summary>
internal sealed class ScreenContext : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> posts = [];
    private readonly Stack<(SendOrPostCallback, object?)> reversed = [];
    private int reverseCount;

    /// <summary>次に送られる <paramref name="count"/> 個を、そろうまで待って、逆の順に行う。</summary>
    public void ReverseNext(int count)
    {
        lock (reversed)
        {
            reverseCount = count;
        }
    }

    /// <summary>画面と同じように、続きを 1 本のスレッドで順に行う（ほぼ同時に終わる操作を試すとき）。終わらなければ失敗にする。</summary>
    public static Task RunAsync(Func<ScreenContext, Task> test) =>
        Task.Factory.StartNew(() => new ScreenContext().Run(test), TaskCreationOptions.LongRunning)
            .Unwrap()
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

    private Task Run(Func<ScreenContext, Task> test)
    {
        SetSynchronizationContext(this);
        var running = test(this);
        _ = running.ContinueWith(_ => posts.CompleteAdding(), TaskScheduler.Default);
        foreach (var (callback, state) in posts.GetConsumingEnumerable())
        {
            callback(state);
        }

        return running;
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        lock (reversed)
        {
            if (reverseCount == 0)
            {
                posts.Add((d, state));
                return;
            }

            reversed.Push((d, state));
            if (--reverseCount == 0)
            {
                while (reversed.TryPop(out var post))
                {
                    posts.Add(post);
                }
            }
        }
    }
}
