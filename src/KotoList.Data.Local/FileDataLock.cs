using System.Diagnostics;
using KotoList.Core.Abstractions;

namespace KotoList.Data.Local;

/// <summary>
/// ロック用のファイルを排他で開く <see cref="IDataLock"/>。プロセスが途中で落ちても、ファイルが閉じるのでロックは外れる。
/// </summary>
/// <remarks>ファイルは消さずに残す（消すと、別のプロセスが同じ名前の別のファイルを開いて、同時に取れることがあるため）。</remarks>
/// <param name="path">ロック用のファイルのパス。フォルダーは先に作っておくこと。</param>
/// <param name="timeout">待つ時間の上限。</param>
public sealed class FileDataLock(string path, TimeSpan timeout) : IDataLock
{
    /// <summary>待つ時間の既定の上限。</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(25);

    public async Task<IDisposable> AcquireAsync(CancellationToken ct = default, TimeSpan? maxWait = null)
    {
        var limit = maxWait < timeout ? maxWait.Value : timeout;
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, bufferSize: 1);
            }
            catch (IOException ex) when (ex.HResult is SharingViolation or LockViolation)
            {
                if (Stopwatch.GetElapsedTime(started) >= limit)
                {
                    throw new DataLockTimeoutException(limit, ex);
                }
            }

            await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
        }
    }
}
