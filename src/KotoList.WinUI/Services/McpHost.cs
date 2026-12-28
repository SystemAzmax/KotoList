using System.Globalization;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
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
/// データベースは読むだけで、作ったり形を変えたりしない（アプリが起動時に行う）。
/// </remarks>
internal static class McpHost
{
    public static async Task RunAsync()
    {
        // エラーの文も、アプリで選んだ表示の言語に合わせる
        var culture = new CultureInfo(
            AppDisplayLanguage.ResourceLanguage(new LocalAppSettings().DisplayLanguage, App.GetWindowsCulture()));
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;

        var localFolder = ApplicationData.Current.LocalFolder.Path;
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
        });

        // ライブラリの細かい記録には、やり取りの中身が入ることがあるので、警告以上だけにする
        builder.Logging.AddProvider(new FileLoggerProvider(
            Path.Combine(localFolder, "Logs"), LogLevel.Information, FileLoggerProvider.McpPrefix));
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Logging.AddFilter("ModelContextProtocol", LogLevel.Warning);

        var version = Package.Current.Id.Version;
        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.AddKotoListLocalData(Path.Combine(localFolder, "kotolist.db"), readOnly: true);
        builder.Services
            .AddKotoListMcpServer($"{version.Major}.{version.Minor}.{version.Build}")
            .WithStdioServerTransport();

        using var host = builder.Build();
        await host.RunAsync().ConfigureAwait(false);
    }
}
