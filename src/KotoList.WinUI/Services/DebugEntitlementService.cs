using KotoList.Core.Abstractions;
using KotoList.Core.Models;

namespace KotoList.WinUI.Services;

/// <summary>
/// 開発版（Debug ビルド）の <see cref="IEntitlementService"/>。ストアにはつながず、「購入」するとすぐ購入したことになる。
/// 購入したことは、ローカル フォルダーの <see cref="FileName"/> で覚える（消すと購入していない状態に戻り、返金のときの動きを試せる）。
/// </summary>
/// <param name="folder">購入したことを覚えるファイルを置くフォルダー。</param>
public sealed class DebugEntitlementService(string folder) : IEntitlementService
{
    /// <summary>購入したことを覚えるファイルの名前。</summary>
    public const string FileName = "debug-sync-license.txt";

    private string FilePath => Path.Combine(folder, FileName);

    public Task<SyncLicenseState> GetSyncLicenseAsync() =>
        Task.FromResult(File.Exists(FilePath) ? SyncLicenseState.Licensed : SyncLicenseState.NotLicensed);

    public async Task<SyncPurchaseResult> PurchaseSyncAsync()
    {
        if (File.Exists(FilePath))
        {
            return SyncPurchaseResult.AlreadyPurchased;
        }

        await File.WriteAllTextAsync(FilePath, "開発版で購入したことにしています。消すと購入していない状態に戻ります。");
        return SyncPurchaseResult.Succeeded;
    }
}
