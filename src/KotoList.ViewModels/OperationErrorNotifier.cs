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

    /// <summary>
    /// 失敗を知らせている途中か。この間は、入力欄からカーソルが外れても保存を始めない。ダイアログを開いただけで外れるので、
    /// 始めると、失敗が続く間は、閉じてカーソルが戻るたびに、また失敗して知らせることになるため。
    /// </summary>
    public bool IsShowing { get; private set; }

    /// <summary>失敗を知らせる。ほかの失敗を知らせている途中なら、覚えるだけで戻る。</summary>
    /// <param name="kind">失敗の種類。</param>
    /// <param name="keepsInput">
    /// 入力が残っていて、もう一度保存する失敗か（<see cref="OperationError.KeepsInput"/>）。知らせている途中なら、覚えない
    /// （入力は画面に残っていて、あとでもう一度保存するので、重ねて知らせない）。
    /// </param>
    public async Task NotifyAsync(OperationErrorKind kind, bool keepsInput = false)
    {
        if (IsShowing && keepsInput)
        {
            return;
        }

        if (!waiting.Contains(kind))
        {
            waiting.Add(kind);
        }

        if (IsShowing)
        {
            return;
        }

        IsShowing = true;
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
            IsShowing = false;
        }
    }
}
