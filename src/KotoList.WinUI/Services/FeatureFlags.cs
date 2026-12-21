namespace KotoList.WinUI.Services;

/// <summary>
/// 作っている途中の機能を、リリースビルドでは隠すための値（v2 実装計画書 2 章）。1.1.0 を出すときに外す。
/// </summary>
internal static class FeatureFlags
{
    /// <summary>端末間の同期（設定画面の「同期」の項目と、同期のきっかけ）。Debug ビルドだけで使える。</summary>
    public static bool IsSyncEnabled { get; } =
#if DEBUG
        true;
#else
        false;
#endif
}
