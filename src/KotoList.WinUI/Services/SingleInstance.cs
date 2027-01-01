using Microsoft.Windows.AppLifecycle;

namespace KotoList.WinUI.Services;

/// <summary>
/// 画面のあるアプリを 1 つだけにする。2 つ目を起動したら、先に動いているアプリに知らせて終わる
/// （片方の変更がもう片方に出なかったり、同期の状態のファイルを上書きし合ったりしないように）。MCP サーバーは含めない。
/// </summary>
internal static class SingleInstance
{
    private const string Key = "main";

    /// <summary>知らせた相手が終わる途中だったときに、やり直す回数。</summary>
    private const int MaximumAttempts = 3;

    private static readonly TimeSpan RedirectTimeout = TimeSpan.FromSeconds(5);

    private static bool isMain;

    /// <summary>先に動いているアプリがあれば、そちらに知らせる。</summary>
    /// <param name="isNotificationLaunch">
    /// 通知を押して起動されたか。通知の内容は、このプロセスにだけ届き、ほかに渡せないので、先に動いているアプリがあってもこのプロセスで処理する
    /// （先のアプリが通知を受け取れる間は、Windows が先のアプリに直接届けるので、起動の直後か終わる途中だけで、めったに起きない）。
    /// </param>
    /// <param name="onActivated">あとから起動されたときに行うこと（別のスレッドで呼ばれる）。</param>
    /// <returns>知らせたか（true なら、このプロセスは終わってよい）。</returns>
    public static bool TryRedirect(bool isNotificationLaunch, Action onActivated)
    {
        for (var attempt = 0; attempt < MaximumAttempts; attempt++)
        {
            var main = AppInstance.FindOrRegisterForKey(Key);
            if (main.IsCurrent)
            {
                main.Activated += (_, _) => onActivated();
                isMain = true;
                return false;
            }

            if (isNotificationLaunch)
            {
                return false;
            }

            try
            {
                NativeWindow.AllowBringToFront(main.ProcessId);
                var activation = AppInstance.GetCurrent().GetActivatedEventArgs();

                // 画面のスレッドで直接待つと止まることがあるので、別のスレッドで行う
                if (Task.Run(async () => await main.RedirectActivationToAsync(activation)).Wait(RedirectTimeout))
                {
                    return true;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"先に動いているアプリに知らせられませんでした: {ex}");
            }
        }

        // 知らせられないときは、開けないままにせず、ふつうに起動する
        return false;
    }

    /// <summary>画面を出さずに終わる前に呼ぶ。このあとで起動されたアプリが、終わる途中のプロセスに知らせてしまわないようにする。</summary>
    public static void Release()
    {
        if (isMain)
        {
            AppInstance.GetCurrent().UnregisterKey();
            isMain = false;
        }
    }
}
