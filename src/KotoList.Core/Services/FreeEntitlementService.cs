using KotoList.Core.Abstractions;

namespace KotoList.Core.Services;

/// <summary>
/// v1 用の <see cref="IEntitlementService"/>。常に「無料」を返す。
/// v2 で、サーバー側で管理する有料会員の判定に置き換える（設計書 10.2）。
/// </summary>
public sealed class FreeEntitlementService : IEntitlementService
{
    public Task<bool> HasSyncSubscriptionAsync() => Task.FromResult(false);
}
