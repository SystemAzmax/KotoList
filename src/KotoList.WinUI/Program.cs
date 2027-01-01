using KotoList.WinUI.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace KotoList.WinUI;

/// <summary>
/// 起動の入口。<c>KotoList.exe mcp</c> のときは、画面を出さずに MCP サーバーとして動く（docs\ことリスト MCPサーバーの設計メモ.md の 4 章）。
/// それ以外は、先に動いているアプリがあれば知らせて終わり、無ければ、XAML が自動で作る Main
/// （csproj の DISABLE_XAML_GENERATED_MAIN で止めている）と同じように画面を始める。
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

#if DEBUG
        // 開発版で、AI 連携の書くツールを使える・使えないを切り替える。画面は出さずに終わる（docs\BuildGuide.md）
        if (args is ["ai-tools", var value])
        {
            if (!Enum.TryParse<KotoList.Core.Models.AiToolsLicenseState>(value, ignoreCase: true, out var state) || !Enum.IsDefined(state))
            {
                Environment.Exit(1);
            }

            DebugAiToolsEntitlement.SetState(state);
            return;
        }
#endif

        WinRT.ComWrappersSupport.InitializeComWrappers();
        if (SingleInstance.TryRedirect(App.IsNotificationLaunch, App.OnActivatedAgain))
        {
            return;
        }

        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new ErrorHandlingSynchronizationContext(DispatcherQueue.GetForCurrentThread(), App.TryHandleOperationError));
            _ = new App();
        });
    }
}
