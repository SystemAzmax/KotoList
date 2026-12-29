using Windows.ApplicationModel;

namespace KotoList.WinUI.Services;

/// <summary>
/// 別のプロセス（MCP サーバー）がデータを変えたことを、開いているアプリに知らせる名前付きイベント（設計メモ 3 章）。
/// 名前にパッケージの名前を入れるので、ストア版と開発版は混ざらない。
/// </summary>
/// <remarks>
/// 自動でリセットするイベントなので、続けて知らせても、アプリが受け取るまでは 1 回にまとまる。
/// 何が変わったかは伝えない（アプリはデータベースを読み直す）。
/// </remarks>
internal static class ExternalChangeSignal
{
    private static string Name => $@"Local\{Package.Current.Id.FamilyName}.DataChanged";

    /// <summary>変えたことを知らせる（MCP サーバー側）。アプリを開いていなければ何もしない。</summary>
    public static void Notify()
    {
        if (EventWaitHandle.TryOpenExisting(Name, out var handle))
        {
            using (handle)
            {
                handle.Set();
            }
        }
    }

    /// <summary>
    /// 知らせを受け取れるようにする（アプリ側）。作ってから <see cref="Listen"/> を呼ぶまでに届いた知らせも、失われない。
    /// </summary>
    public static EventWaitHandle Create() => new(initialState: false, EventResetMode.AutoReset, Name);

    /// <summary>知らせが届くたびに <paramref name="received"/> を呼ぶ。スレッド プールのスレッドで呼ばれる。</summary>
    public static RegisteredWaitHandle Listen(EventWaitHandle handle, Action received) =>
        ThreadPool.RegisterWaitForSingleObject(
            handle, (_, _) => received(), state: null, Timeout.InfiniteTimeSpan, executeOnlyOnce: false);
}
