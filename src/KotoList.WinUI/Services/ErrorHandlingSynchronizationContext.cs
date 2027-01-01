using Microsoft.UI.Dispatching;

namespace KotoList.WinUI.Services;

/// <summary>
/// 画面のスレッドの同期コンテキスト（<see cref="DispatcherQueueSynchronizationContext"/> と同じもの）に、例外を受ける所を足したもの。
/// async void の処理とコマンドの例外は、ここを通って画面のスレッドに投げ直される。想定できる失敗なら、ここで受けて知らせる。
/// </summary>
/// <param name="queue">画面のスレッドのキュー。</param>
/// <param name="tryHandle">例外を受ける処理。受けたら true。false なら、そのまま外に出す。</param>
internal sealed class ErrorHandlingSynchronizationContext(DispatcherQueue queue, Func<Exception, bool> tryHandle) : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);
        queue.TryEnqueue(() =>
        {
            try
            {
                d(state);
            }
            catch (Exception ex) when (tryHandle(ex))
            {
            }
        });
    }

    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

    public override SynchronizationContext CreateCopy() => new ErrorHandlingSynchronizationContext(queue, tryHandle);
}
