using System.Globalization;
using System.Reflection;
using KotoList.Core.Services;
using Microsoft.Windows.ApplicationModel.Resources;

namespace KotoList.WinUI.Services;

/// <summary>
/// 実行中のアプリのバージョンなどの情報を取得するクラス（StoreReleaseKit のひな形 App/AppInfoProvider.cs を元にしている）。
/// </summary>
/// <remarks>
/// ひな形は表示言語を <see cref="CultureInfo.CurrentUICulture"/> で決めるが、ことリストは画面の文字列（resw）と
/// 言語をそろえるため、resw の DisplayCulture（日本語の resw なら ja-JP、それ以外は en-US）で決める。
/// </remarks>
public static class AppInfoProvider
{
    /// <summary>使用しているソフトウェアのライセンス表示のファイル名。</summary>
    private const string THIRD_PARTY_NOTICES_FILE_NAME = "ThirdPartyNotices.txt";

    private static readonly ResourceLoader Strings = new();

    /// <summary>
    /// 使用しているソフトウェアのライセンス表示のファイルのパスを取得します。
    /// ファイルはアプリと同じフォルダー（パッケージのフォルダー）に配置されます。
    /// </summary>
    public static string ThirdPartyNoticesPath =>
        Path.Combine(AppContext.BaseDirectory, THIRD_PARTY_NOTICES_FILE_NAME);

    /// <summary>
    /// 表示言語（日本語なら日本語版、それ以外は英語版）の使い方ガイドの URL を取得します。
    /// </summary>
    public static string UserGuideUrl =>
        AppAboutInfo.CreateUserGuideUrl(AppAboutInfo.DOCUMENTS_BASE_URL, StringsCulture);

    /// <summary>
    /// 表示言語（日本語なら日本語版、それ以外は英語版）のリリースノートの URL を取得します。
    /// </summary>
    public static string ReleaseNotesUrl =>
        AppAboutInfo.CreateReleaseNotesUrl(AppAboutInfo.DOCUMENTS_BASE_URL, StringsCulture);

    /// <summary>
    /// 開発者のほかのアプリを紹介するページの URL を取得します。
    /// 日本語なら開発者のサイト、それ以外は Microsoft Store の発行元のアプリの一覧です。
    /// </summary>
    public static string MoreAppsUrl =>
        AppAboutInfo.CreateMoreAppsUrl(AppAboutInfo.APP_LIST_URL, AppAboutInfo.STORE_PUBLISHER_NAME, StringsCulture);

    /// <summary>
    /// Microsoft Store の、このアプリの評価とレビューを書く画面の URL を取得します。
    /// </summary>
    public static string StoreReviewUrl => AppAboutInfo.CreateStoreReviewUrl(AppAboutInfo.STORE_ID);

    /// <summary>画面の文字列（resw）の言語。日本語の resw が選ばれていれば ja-JP、それ以外は en-US。</summary>
    private static CultureInfo StringsCulture
    {
        get
        {
            try
            {
                return CultureInfo.GetCultureInfo(Strings.GetString("DisplayCulture"));
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.CurrentUICulture;
            }
        }
    }

    /// <summary>
    /// アプリ名を取得します。
    /// 画面の文字列が日本語の場合は日本語名、それ以外の場合は英語名を返します。
    /// </summary>
    /// <returns>アプリ名。</returns>
    public static string GetProductName() => AppDisplayName.Get(StringsCulture);

    /// <summary>
    /// アプリのバージョン（Package.appxmanifest のバージョン）を取得します。
    /// </summary>
    /// <returns>バージョン。</returns>
    public static Version GetVersion()
    {
        var version = Windows.ApplicationModel.Package.Current.Id.Version;
        return new Version(version.Major, version.Minor, version.Build, version.Revision);
    }

    /// <summary>
    /// 「このアプリについて」の本文を作成します。
    /// </summary>
    /// <returns>アプリ名・バージョン・著作権表記を含む本文。</returns>
    public static string CreateAboutMessage()
    {
        var copyright = typeof(AppInfoProvider).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;

        return AppAboutInfo.CreateMessage(
            GetProductName(),
            GetVersion(),
            Strings.GetString("About_VersionFormat"),
            copyright);
    }
}
