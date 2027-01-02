using KotoList.Core.Services;

namespace KotoList.ViewModels;

/// <summary>
/// アプリを終わる前（ウィンドウを閉じる、再起動する）と、データを置き換える前（バックアップの読み込み）の保存。
/// 残っている入力を保存し、進行中の変更（完了、期限、削除など）が終わるのを待つ。
/// その間の操作の失敗は、すぐには知らせずに預かる（知らせたあとに保存できて、終わることがあるため）。
/// </summary>
/// <param name="viewModel">入力を持つ画面。</param>
/// <param name="taskService">変更を行うサービス。</param>
/// <param name="settle">終わった操作の例外が <see cref="TryHold"/> に届くまで待つ処理（画面のスレッドのキューが空くまで）。</param>
public sealed class SaveBeforeExit(MainViewModel viewModel, TaskService taskService, Func<Task> settle)
{
    /// <summary>ほかのプロセスがデータを使い終わるのを待つ時間の上限（全部合わせて）。</summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private int holding;

    /// <summary>保存するか、待つものがあるか。</summary>
    public bool IsNeeded => viewModel.TitlesToSaveBeforeExit.Count > 0 || taskService.HasPendingChanges;

    /// <summary>失敗を預かったか（画面が実際のデータと合わなくなっていることがある）。</summary>
    public bool HasHeldFailure { get; private set; }

    /// <summary>
    /// 預かった失敗のうち、もう一度保存できず、利用者に知らせる必要があるもの。無ければ null。
    /// 入力の失敗は、もう一度保存し、だめなら入力が残るので含めない（保存する先が無くなって、入力を捨てるものは含める）。
    /// </summary>
    public OperationErrorKind? FailedOperation { get; private set; }

    /// <summary>保存している間に、もう一度起動されたか、通知から開かれたか。保存だけして、閉じるのをやめる。</summary>
    public bool IsStayRequested { get; private set; }

    /// <summary>もう一度起動されたか、通知から開かれた。保存している途中なら、閉じるのをやめる。</summary>
    public void RequestStay() => IsStayRequested = holding > 0;

    /// <summary>失敗を預かり始める。<see cref="EndHolding"/> と組で呼ぶ。</summary>
    public void BeginHolding()
    {
        if (holding++ == 0)
        {
            HasHeldFailure = false;
            FailedOperation = null;
            IsStayRequested = false;
        }
    }

    /// <summary>失敗を預かるのをやめる。預かったものは、次に預かり始めるまで残る。</summary>
    public void EndHolding() => holding--;

    /// <summary>預かっている間なら、操作の失敗を預かる。</summary>
    /// <returns>預かったか。false なら、すぐに知らせる。</returns>
    public bool TryHold(Exception exception, OperationErrorKind kind)
    {
        if (holding == 0)
        {
            return false;
        }

        HasHeldFailure = true;
        if (!OperationError.IsInput(exception) || kind == OperationErrorKind.NotFound)
        {
            FailedOperation ??= kind;
        }

        return true;
    }

    /// <summary>知らせる必要がある失敗を受け取る（同じものを 2 回知らせないよう、受け取ったら忘れる）。</summary>
    public OperationErrorKind? TakeFailedOperation()
    {
        var kind = FailedOperation;
        FailedOperation = null;
        return kind;
    }

    /// <summary>
    /// 残っている入力を保存し、進行中の変更が終わるのを待つ。詳細ペインは開いたままにする。
    /// 入力のほかの操作に失敗しても例外にしない（<see cref="FailedOperation"/> を見る）。
    /// </summary>
    /// <param name="waitLimit">ほかのプロセスを待つ時間の上限。null なら <see cref="WaitLimit"/>。</param>
    /// <exception cref="Exception">保存できない入力が残っている。</exception>
    public Task SaveAsync(TimeSpan? waitLimit = null) => SaveAsync(viewModel.SaveInputBeforeExitAsync, waitLimit ?? WaitLimit);

    /// <summary>入力を保存して詳細ペインを閉じ、進行中の変更が終わるのを待つ（再起動と、データの置き換えの前）。</summary>
    /// <exception cref="Exception">保存できない入力が残っているか、ほかの操作に失敗した。</exception>
    public async Task CloseDetailAsync()
    {
        BeginHolding();
        try
        {
            await SaveAsync(viewModel.CloseDetailAsync, WaitLimit);
        }
        finally
        {
            EndHolding();
        }

        if (FailedOperation is not null)
        {
            throw new InvalidOperationException("完了できなかった操作があります。");
        }
    }

    private async Task SaveAsync(Func<Task> save, TimeSpan waitLimit)
    {
        using var limit = taskService.LimitWaiting(waitLimit);

        // 待つ間に、また入力や操作をしていることがある
        do
        {
            try
            {
                await save();
            }
            finally
            {
                await taskService.WhenChangesFinishedAsync();
                await settle();
            }
        }
        while (IsNeeded);
    }
}
