using System.Runtime.InteropServices;

namespace KotoList.WinUI.Services;

/// <summary>Windows App SDK に無い、ウィンドウの操作（user32.dll）。</summary>
internal static class NativeWindow
{
    private const uint IconError = 0x10;
    private const uint SetForeground = 0x10000;
    private const double DefaultDpi = 96;

    /// <summary>ウィンドウがある画面の拡大率（100% なら 1）。</summary>
    public static double GetScale(nint window) => GetDpiForWindow(window) is > 0 and var dpi ? dpi / DefaultDpi : 1;

    /// <summary>ウィンドウを最前面に出す。</summary>
    public static void BringToFront(nint window) => SetForegroundWindow(window);

    /// <summary>ほかのプロセスが、自分のウィンドウを最前面に出すことを許す（利用者が起動したばかりのプロセスから呼ぶ）。</summary>
    public static void AllowBringToFront(uint processId) => AllowSetForegroundWindow(processId);

    /// <summary>画面を作る前に、エラーを知らせる。閉じるまで待つ。</summary>
    public static void ShowError(string title, string message) => MessageBoxW(0, message, title, IconError | SetForeground);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetDpiForWindow(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(nint owner, string text, string caption, uint type);
}
