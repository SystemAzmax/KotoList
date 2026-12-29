using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.Extensions.Logging;
using Windows.Services.Store;

namespace KotoList.WinUI.Services;

/// <summary>
/// Microsoft Store の買い切りのアドオン「AI 連携」での判定と購入（設計メモ 6 章）。アプリと MCP サーバーの両方で使う。
/// 独自のキャッシュは持たず、毎回ストアのライセンスを読む（オフラインでも、Windows が持っている情報で答える）。
/// MCP サーバーを動かしたまま購入しても、次の呼び出しから使えるようにするため。
/// </summary>
/// <param name="windowHandleProvider">購入の画面を出すウィンドウのハンドル。</param>
public sealed partial class StoreAiToolsEntitlement(Func<nint> windowHandleProvider, ILogger<StoreAiToolsEntitlement> logger)
    : IAiToolsEntitlement
{
    /// <summary>
    /// AI 連携のアドオンの Store ID（`9` で始まる 12 文字）。Partner Center でアドオンを作ったら入れる。
    /// 空のうちは「購入していない」とし、購入もできない（入れ忘れたまま出しても、有料の機能が無料で開かないように）。
    /// </summary>
    public const string AddOnStoreId = "";

    public async Task<AiToolsLicenseState> GetLicenseAsync()
    {
        if (string.IsNullOrEmpty(AddOnStoreId))
        {
            return AiToolsLicenseState.NotLicensed;
        }

        try
        {
            var license = await StoreContext.GetDefault().GetAppLicenseAsync();

            // SkuStoreId は「Store ID/SKU」の形
            var active = license.AddOnLicenses.Values.Any(l =>
                l.IsActive && l.SkuStoreId.StartsWith(AddOnStoreId, StringComparison.OrdinalIgnoreCase));
            return active ? AiToolsLicenseState.Licensed : AiToolsLicenseState.NotLicensed;
        }
        catch (Exception ex)
        {
            LogLicenseFailed(logger, ex.GetType().FullName, ex.HResult);
            return AiToolsLicenseState.Unknown;
        }
    }

    public async Task<AiToolsPurchaseResult> PurchaseAsync()
    {
        if (string.IsNullOrEmpty(AddOnStoreId))
        {
            return AiToolsPurchaseResult.Failed;
        }

        try
        {
            // WinUI 3 では、購入の画面を出すウィンドウを関連付ける必要がある
            var context = StoreContext.GetDefault();
            WinRT.Interop.InitializeWithWindow.Initialize(context, windowHandleProvider());

            var result = await context.RequestPurchaseAsync(AddOnStoreId);
            if (result.ExtendedError is { } error)
            {
                LogPurchaseError(logger, result.Status, error.HResult);
            }

            return result.Status switch
            {
                StorePurchaseStatus.Succeeded => AiToolsPurchaseResult.Succeeded,
                StorePurchaseStatus.AlreadyPurchased => AiToolsPurchaseResult.AlreadyPurchased,
                StorePurchaseStatus.NotPurchased => AiToolsPurchaseResult.Canceled,
                _ => AiToolsPurchaseResult.Failed,
            };
        }
        catch (Exception ex)
        {
            LogPurchaseFailed(logger, ex.GetType().FullName, ex.HResult);
            return AiToolsPurchaseResult.Failed;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "ストアのライセンスを読めませんでした: {ExceptionType} (HResult 0x{HResult:X8})")]
    private static partial void LogLicenseFailed(ILogger logger, string? exceptionType, int hResult);

    [LoggerMessage(Level = LogLevel.Warning, Message = "購入の結果: {Status} (HResult 0x{HResult:X8})")]
    private static partial void LogPurchaseError(ILogger logger, StorePurchaseStatus status, int hResult);

    [LoggerMessage(Level = LogLevel.Error, Message = "購入の画面を出せませんでした: {ExceptionType} (HResult 0x{HResult:X8})")]
    private static partial void LogPurchaseFailed(ILogger logger, string? exceptionType, int hResult);
}
