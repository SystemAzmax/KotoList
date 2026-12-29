using KotoList.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;
#if !DEBUG
using Microsoft.Extensions.Logging;
#endif

namespace KotoList.WinUI.Services;

/// <summary>AI 連携の書くツールの判定の DI 登録。アプリと MCP サーバーで、同じ決め方にする。</summary>
internal static class AiToolsServiceCollectionExtensions
{
    /// <summary>ストア版はアドオンのライセンス、開発版は保存した状態で判定する。</summary>
    /// <param name="services">サービスの登録先。</param>
    /// <param name="windowHandleProvider">購入の画面を出すウィンドウのハンドル。</param>
    public static IServiceCollection AddAiToolsEntitlement(this IServiceCollection services, Func<nint> windowHandleProvider) =>
#if DEBUG
        services.AddSingleton<IAiToolsEntitlement, DebugAiToolsEntitlement>();
#else
        services.AddSingleton<IAiToolsEntitlement>(sp => new StoreAiToolsEntitlement(
            windowHandleProvider, sp.GetRequiredService<ILogger<StoreAiToolsEntitlement>>()));
#endif
}
