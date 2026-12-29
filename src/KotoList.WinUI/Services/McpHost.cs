using KotoList.Core.Abstractions;
using KotoList.Core.Services;
using KotoList.Data.Local;
using KotoList.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Windows.ApplicationModel;
using Windows.Storage;

namespace KotoList.WinUI.Services;

/// <summary>
/// 画面を出さない MCP サーバー。AI のアプリが起動し、標準入出力でやり取りする。標準入力が閉じたら終わる。
/// </summary>
/// <remarks>
/// 標準出力は MCP のやり取り専用。ログはファイルにだけ書く。
/// データベースを作ったり、形を変えたりはしない（アプリが起動時に行う）。同期も行わず、開いているアプリに知らせて任せる。
/// </remarks>
internal static class McpHost
{
    public static async Task RunAsync()
    {
        // エラーの文と、予約する通知のボタンの文字も、アプリで選んだ表示の言語に合わせる
        App.ApplyDisplayLanguage(new LocalAppSettings().DisplayLanguage);

        var localFolder = ApplicationData.Current.LocalFolder.Path;
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
        });

        // ライブラリの細かい記録には、やり取りの中身が入ることがあるので、警告以上だけにする
        builder.Logging.AddProvider(new FileLoggerProvider(
            Path.Combine(localFolder, "Logs"), LogLevel.Information, FileLoggerProvider.McpPrefix, McpLogFilter.IsListenCanceled));
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Logging.AddFilter("ModelContextProtocol", LogLevel.Warning);

        var version = Package.Current.Id.Version;
        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.AddSingleton<IAppSettings, LocalAppSettings>();
        builder.Services.AddSingleton<IReminderScheduler, ToastReminderScheduler>();
        builder.Services.AddSingleton<TaskService>();
        builder.Services.AddAiToolsEntitlement(() => 0); // 購入の画面は、アプリの側だけで出す
        builder.Services.AddKotoListLocalData(Path.Combine(localFolder, "kotolist.db"), createIfMissing: false);
        builder.Services
            .AddKotoListMcpServer($"{version.Major}.{version.Minor}.{version.Build}")
            .WithStdioServerTransport();

        using var host = builder.Build();
        host.Services.GetRequiredService<TaskService>().DataChanged += (_, _) => ExternalChangeSignal.Notify();
        await host.RunAsync().ConfigureAwait(false);
    }
}
