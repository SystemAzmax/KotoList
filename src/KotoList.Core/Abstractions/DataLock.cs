namespace KotoList.Core.Abstractions;

/// <summary>
/// 端末の中のデータを変える処理を、プロセスをまたいで 1 つずつ行うためのロック（アプリと MCP サーバー。設計メモ 3 章）。
/// 同じプロセスの中の順番待ちは <see cref="Services.TaskService"/> が行う。
/// </summary>
public interface IDataLock
{
    /// <summary>ほかのプロセスが変え終わるのを待って、ロックを取る。返したものを破棄すると、ロックを外す。</summary>
    /// <param name="ct">待つのをやめるとき。</param>
    /// <param name="maxWait">待つ時間の上限を、決まった時間より短くするとき。0 でも 1 回は試す。</param>
    /// <exception cref="DataLockTimeoutException">上限まで待っても取れなかった。何も変えていない。</exception>
    Task<IDisposable> AcquireAsync(CancellationToken ct = default, TimeSpan? maxWait = null);
}

/// <summary>ほかのプロセスが変え終わらず、データを変えられなかった。</summary>
public sealed class DataLockTimeoutException(TimeSpan timeout, Exception? innerException = null)
    : Exception($"ほかのプロセスがデータを変えている途中で、{timeout.TotalSeconds:0} 秒待っても終わりませんでした。", innerException);
