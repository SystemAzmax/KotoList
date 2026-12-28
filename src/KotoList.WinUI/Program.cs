using KotoList.WinUI.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace KotoList.WinUI;

/// <summary>
/// 起動の入口。<c>KotoList.exe mcp</c> のときは、画面を出さずに MCP サーバーとして動く（docs\ことリスト MCPサーバーの設計メモ.md の 4 章）。
/// それ以外は、XAML が自動で作る Main（csproj の DISABLE_XAML_GENERATED_MAIN で止めている）と同じことをする。
/// </summary>
public static class Program
{
    private const string McpArgument = "mcp";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is [McpArgument, ..])
        {
            McpHost.RunAsync().GetAwaiter().GetResult();
            return;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
    }
}
