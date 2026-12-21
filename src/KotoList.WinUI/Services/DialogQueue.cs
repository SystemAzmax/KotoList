using Microsoft.UI.Xaml.Controls;

namespace KotoList.WinUI.Services;

/// <summary>
/// ContentDialog を 1 つずつ出す。同じウィンドウで 2 つ目を出すと例外になるので、
/// 同期のダイアログ（自動で出る）とほかのダイアログが重なったときは、前のものが閉じるまで待つ。
/// </summary>
internal static class DialogQueue
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        await Gate.WaitAsync();
        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            Gate.Release();
        }
    }
}
