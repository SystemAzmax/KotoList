using System.Data.Common;
using KotoList.Core.Abstractions;

namespace KotoList.ViewModels;

/// <summary>操作の途中で起きることが想定できる失敗（利用者に知らせて、そのまま使い続けられるもの）。文は UI 側で決める。</summary>
public enum OperationErrorKind
{
    /// <summary>対象のタスク、リスト、ステップが、同期や AI 連携で消えていた。</summary>
    NotFound,

    /// <summary>ほかの処理がデータを使い続けていて、待つ時間の上限を超えた。</summary>
    Busy,

    /// <summary>データを読み書きできなかった（ディスクの空きが無いなど）。</summary>
    Storage,

    /// <summary>保存できなかった入力と同じ所がほかで変わっていて、どちらを使うか利用者に選んでもらう。</summary>
    Conflict,
}

/// <summary>例外を、想定できる失敗に分ける。</summary>
public static class OperationError
{
    private const string InputKey = "KotoList.Input";

    /// <summary>
    /// 入力の保存（タイトル、メモ、タスクとステップの追加）の失敗だと印を付ける。
    /// 入力は残っていて、あとでもう一度保存するので、ほかの操作の失敗と分けて扱う（<see cref="SaveBeforeExit"/>）。
    /// </summary>
    public static void MarkAsInput(Exception exception) => exception.Data[InputKey] = true;

    /// <summary>入力の保存の失敗か。</summary>
    public static bool IsInput(Exception exception) => exception.Data.Contains(InputKey);

    /// <summary>入力の保存の失敗で、入力が残っていて、もう一度保存するか（保存する先が無くなったときは、入力を捨てるので含めない）。</summary>
    public static bool KeepsInput(Exception exception, OperationErrorKind kind) =>
        IsInput(exception) && kind != OperationErrorKind.NotFound;

    /// <returns>失敗の種類。想定していない例外（プログラムの誤りなど）なら null。</returns>
    public static OperationErrorKind? Classify(Exception? exception)
    {
        // EF Core の例外（DbUpdateException）は、データベースの例外を中に持つ
        for (var ex = exception; ex is not null; ex = ex.InnerException)
        {
            switch (ex)
            {
                case UnsavedInputConflictException:
                    return OperationErrorKind.Conflict;
                case KeyNotFoundException:
                    return OperationErrorKind.NotFound;
                case DataLockTimeoutException:
                    return OperationErrorKind.Busy;
                case DbException or IOException or UnauthorizedAccessException:
                    return OperationErrorKind.Storage;
            }
        }

        return null;
    }
}
