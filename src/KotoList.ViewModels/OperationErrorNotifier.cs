namespace KotoList.ViewModels;

/// <summary>
/// 操作の失敗を、1 つずつ順に知らせる。知らせている間に起きた失敗も覚えておき、そのあとで知らせる
/// （同じ種類のものは、何回起きても 1 回にまとめる）。画面のスレッドだけで使う。
/// </summary>
/// <param name="show">知らせる処理（ダイアログを閉じると終わる）。</param>
public sealed class OperationErrorNotifier(Func<OperationErrorKind, Task> show)
{
    /// <summary>まだ知らせていない失敗（起きた順）。</summary>
    private readonly List<OperationErrorKind> waiting = [];

    private bool showing;

    /// <summary>失敗を知らせる。ほかの失敗を知らせている途中なら、覚えるだけで戻る。</summary>
    public async Task NotifyAsync(OperationErrorKind kind)
    {
        if (!waiting.Contains(kind))
        {
            waiting.Add(kind);
        }

        if (showing)
        {
            return;
        }

        showing = true;
        try
        {
            while (waiting.Count > 0)
            {
                var next = waiting[0];
                waiting.RemoveAt(0);
                await show(next);
            }
        }
        finally
        {
            showing = false;
        }
    }
}
