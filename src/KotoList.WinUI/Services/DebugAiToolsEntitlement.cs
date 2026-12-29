#if DEBUG
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Windows.Storage;

namespace KotoList.WinUI.Services;

/// <summary>
/// 開発版の判定。開発版にはストアのアドオンが無いので、パッケージのローカル設定に保存した状態で答える（既定は「使える」）。
/// <c>kotolist-dev ai-tools NotLicensed</c> で状態を変える（docs\BuildGuide.md）。購入のボタンを押すと「使える」になる。
/// アプリと MCP サーバーで同じ設定を読むので、動かしたまま切り替わることも確かめられる。
/// </summary>
internal sealed class DebugAiToolsEntitlement : IAiToolsEntitlement
{
    private const string Key = "DebugAiToolsLicense";

    public static void SetState(AiToolsLicenseState state) =>
        ApplicationData.Current.LocalSettings.Values[Key] = state.ToString();

    public Task<AiToolsLicenseState> GetLicenseAsync() => Task.FromResult(
        Enum.TryParse<AiToolsLicenseState>(ApplicationData.Current.LocalSettings.Values[Key] as string, out var state)
            ? state
            : AiToolsLicenseState.Licensed);

    public Task<AiToolsPurchaseResult> PurchaseAsync()
    {
        SetState(AiToolsLicenseState.Licensed);
        return Task.FromResult(AiToolsPurchaseResult.Succeeded);
    }
}
#endif
