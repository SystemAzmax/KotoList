using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.Extensions.Logging;
using Windows.Services.Store;

namespace KotoList.WinUI.Services;

/// <summary>
/// Microsoft Store の買い切りのアドオン「同期」で判定し、購入する。
/// 使っていない：2026-12-22 に Windows 版は同期も含めて無料にしたので、アドオンで売る案の実装を参考に残している（設計書 10.2、docs/StoreAddOns.md）。
/// 独自のキャッシュは持たず、ストアのライセンスの情報をそのまま使う（オフラインでも Windows が持っている情報で答える）。
/// </summary>
/// <param name="windowHandleProvider">購入の画面を出すウィンドウのハンドル。</param>
public sealed partial class StoreEntitlementService(Func<nint> windowHandleProvider, ILogger<StoreEntitlementService> logger)
    : IEntitlementService
{
    /// <summary>
    /// 同期のアドオンの Store ID（`9` で始まる 12 文字。製品 ID は KotoListSync。docs/StoreAddOns.md）。
    /// Partner Center でアドオンを作ったら入れる。空のうちは「購入していない」とし、購入もできない。
    /// </summary>
    public const string SyncStoreId = "";

    private StoreContext? context;

    public async Task<SyncLicenseState> GetSyncLicenseAsync()
    {
        if (string.IsNullOrEmpty(SyncStoreId))
        {
            return SyncLicenseState.NotLicensed;
        }

        try
        {
            var license = await GetContext().GetAppLicenseAsync();
            var active = license.AddOnLicenses.Values.Any(l =>
                l.IsActive && l.SkuStoreId.StartsWith(SyncStoreId, StringComparison.OrdinalIgnoreCase));
            return active ? SyncLicenseState.Licensed : SyncLicenseState.NotLicensed;
        }
        catch (Exception ex)
        {
            // ストアの情報を読めない。すでに同期している人の同期は止めない
            LogLicenseFailed(logger, ex.GetType().FullName, ex.HResult);
            return SyncLicenseState.Unknown;
        }
    }

    public async Task<SyncPurchaseResult> PurchaseSyncAsync()
    {
        if (string.IsNullOrEmpty(SyncStoreId))
        {
            return SyncPurchaseResult.Failed;
        }

        try
        {
            var result = await GetContext().RequestPurchaseAsync(SyncStoreId);
            if (result.ExtendedError is { } error)
            {
                LogPurchaseError(logger, result.Status, error.HResult);
            }

            return result.Status switch
            {
                StorePurchaseStatus.Succeeded => SyncPurchaseResult.Succeeded,
                StorePurchaseStatus.AlreadyPurchased => SyncPurchaseResult.AlreadyPurchased,
                StorePurchaseStatus.NotPurchased => SyncPurchaseResult.Canceled,
                StorePurchaseStatus.NetworkError => SyncPurchaseResult.NetworkError,
                _ => SyncPurchaseResult.Failed,
            };
        }
        catch (Exception ex)
        {
            LogPurchaseFailed(logger, ex.GetType().FullName, ex.HResult);
            return SyncPurchaseResult.Failed;
        }
    }

    private StoreContext GetContext()
    {
        if (context is null)
        {
            context = StoreContext.GetDefault();

            // WinUI 3 では、購入の画面を出すウィンドウを関連付ける必要がある
            WinRT.Interop.InitializeWithWindow.Initialize(context, windowHandleProvider());
        }

        return context;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "ストアのライセンスを読めませんでした: {ExceptionType} (HResult 0x{HResult:X8})")]
    private static partial void LogLicenseFailed(ILogger logger, string? exceptionType, int hResult);

    [LoggerMessage(Level = LogLevel.Warning, Message = "購入の結果: {Status} (HResult 0x{HResult:X8})")]
    private static partial void LogPurchaseError(ILogger logger, StorePurchaseStatus status, int hResult);

    [LoggerMessage(Level = LogLevel.Error, Message = "購入の画面を出せませんでした: {ExceptionType} (HResult 0x{HResult:X8})")]
    private static partial void LogPurchaseFailed(ILogger logger, string? exceptionType, int hResult);
}
