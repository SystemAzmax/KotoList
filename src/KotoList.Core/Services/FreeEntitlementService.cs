using KotoList.Core.Abstractions;
using KotoList.Core.Models;

namespace KotoList.Core.Services;

/// <summary>
/// Windows 版の <see cref="IEntitlementService"/>。Windows 版は同期も含めてすべて無料なので、常に「購入済み」と答える（設計書 10.2）。
/// そのため、同期をオンにするときも起動したときも、購入の案内やライセンスが無いときの扱いは起きない。
/// </summary>
public sealed class FreeEntitlementService : IEntitlementService
{
    public Task<SyncLicenseState> GetSyncLicenseAsync() => Task.FromResult(SyncLicenseState.Licensed);

    public Task<SyncPurchaseResult> PurchaseSyncAsync() => Task.FromResult(SyncPurchaseResult.AlreadyPurchased);
}
