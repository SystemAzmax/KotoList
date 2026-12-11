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
        AppAboutInfo.CreateUserGuideUrl(AppAboutInfo.USER_GUIDE_BASE_URL, StringsCulture);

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
    /// アプリのバージョンと、ストア版（パッケージあり）かどうかを取得します。
    /// ストア版は Package.appxmanifest のバージョン、
    /// パッケージなしで動いている場合は csproj の Version から作られるアセンブリのバージョンを返します。
    /// </summary>
    /// <returns>バージョンと、ストア版かどうか。</returns>
    public static (Version Version, bool IsPackaged) GetVersion()
    {
        try
        {
            var version = Windows.ApplicationModel.Package.Current.Id.Version;
            return (new Version(version.Major, version.Minor, version.Build, version.Revision), true);
        }
        catch (Exception)
        {
            // パッケージなしでは Package.Current を使えないため、アセンブリのバージョンを使う
            var assemblyVersion = typeof(AppInfoProvider).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
            return (assemblyVersion, false);
        }
    }

    /// <summary>
    /// 「このアプリについて」の本文を作成します。
    /// </summary>
    /// <returns>アプリ名・バージョン・著作権表記を含む本文。</returns>
    public static string CreateAboutMessage()
    {
        var (version, isPackaged) = GetVersion();
        var copyright = typeof(AppInfoProvider).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;

        return AppAboutInfo.CreateMessage(
            GetProductName(),
            version,
            Strings.GetString("About_VersionFormat"),
            Strings.GetString(isPackaged ? "About_EditionStore" : "About_EditionExe"),
            copyright);
    }
}
