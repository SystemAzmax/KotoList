using System.Globalization;
using KotoList.Core.Services;

namespace KotoList.Core.Tests.Services;

/// <summary>
/// <see cref="AppAboutInfo"/> のテスト。
/// 「このアプリについて」に表示するバージョンと本文を検証します。
/// </summary>
public class AppAboutInfoTests
{
    /// <summary>
    /// バージョンの 4 つ目の数字が 0 の場合は省き、0 以外の場合は表示することを検証します。
    /// </summary>
    /// <param name="version">表示するバージョン。</param>
    /// <param name="expected">期待する表示。</param>
    [Theory]
    [InlineData("1.0.0.0", "1.0.0")]
    [InlineData("1.2.3.0", "1.2.3")]
    [InlineData("1.2.3.4", "1.2.3.4")]
    [InlineData("1.2", "1.2.0")]
    public void FormatVersion_バージョン_リビジョンが0なら省いて表示する(string version, string expected)
    {
        var text = AppAboutInfo.FormatVersion(Version.Parse(version));

        text.ShouldBe(expected);
    }

    /// <summary>
    /// 本文に、アプリ名・バージョン・著作権表記が入ることを検証します（日本語の書式）。
    /// </summary>
    [Fact]
    public void CreateMessage_日本語の書式_バージョンと著作権表記を含む()
    {
        var message = AppAboutInfo.CreateMessage(
            "ことリスト",
            new Version(1, 2, 3, 0),
            "バージョン {0}",
            "© 2026 SystemAzmax");

        message.ShouldBe("ことリスト\nバージョン 1.2.3\n\n© 2026 SystemAzmax");
    }

    /// <summary>
    /// 英語の書式でも、同じ並びの本文になることを検証します。
    /// </summary>
    [Fact]
    public void CreateMessage_英語の書式_バージョンと著作権表記を含む()
    {
        var message = AppAboutInfo.CreateMessage(
            "KotoList",
            new Version(1, 0, 0, 0),
            "Version {0}",
            "© 2026 SystemAzmax");

        message.ShouldBe("KotoList\nVersion 1.0.0\n\n© 2026 SystemAzmax");
    }

    /// <summary>
    /// 著作権表記が無い場合は、著作権表記の行を出さないことを検証します。
    /// </summary>
    [Fact]
    public void CreateMessage_著作権表記が無い場合_著作権表記の行を出さない()
    {
        var message = AppAboutInfo.CreateMessage(
            "ことリスト",
            new Version(1, 0, 0, 0),
            "バージョン {0}",
            null);

        message.ShouldBe("ことリスト\nバージョン 1.0.0");
    }

    /// <summary>
    /// 表示言語が日本語なら日本語版、それ以外なら英語版の使い方ガイドの URL になることを検証します。
    /// フォルダーの URL の最後に「/」があっても、重ねないことも検証します。
    /// </summary>
    [Theory]
    [InlineData("https://example.com/docs", "ja-JP", "https://example.com/docs/UserGuide_ja.md")]
    [InlineData("https://example.com/docs/", "ja", "https://example.com/docs/UserGuide_ja.md")]
    [InlineData("https://example.com/docs", "en-US", "https://example.com/docs/UserGuide.md")]
    [InlineData("https://example.com/docs", "fr-FR", "https://example.com/docs/UserGuide.md")]
    public void CreateUserGuideUrl_表示言語_日本語なら日本語版でそれ以外は英語版を返す(string baseUrl, string cultureName, string expected)
    {
        var url = AppAboutInfo.CreateUserGuideUrl(baseUrl, CultureInfo.GetCultureInfo(cultureName));

        url.ShouldBe(expected);
    }

    /// <summary>
    /// 使い方ガイドの URL が、このアプリのリポジトリの docs フォルダーのガイドを指すことを検証します。
    /// </summary>
    [Fact]
    public void DocumentsBaseUrl_リポジトリのdocsフォルダー_使い方ガイドを指す()
    {
        var url = AppAboutInfo.CreateUserGuideUrl(AppAboutInfo.DOCUMENTS_BASE_URL, CultureInfo.GetCultureInfo("en-US"));

        url.ShouldBe("https://github.com/SystemAzmax/KotoList/blob/master/docs/UserGuide.md");
    }

    /// <summary>
    /// 表示言語が日本語なら日本語版、それ以外なら英語版のリリースノートの URL になることを検証します。
    /// </summary>
    [Theory]
    [InlineData("https://example.com/docs", "ja-JP", "https://example.com/docs/ReleaseNotes_ja.md")]
    [InlineData("https://example.com/docs/", "ja", "https://example.com/docs/ReleaseNotes_ja.md")]
    [InlineData("https://example.com/docs", "en-US", "https://example.com/docs/ReleaseNotes.md")]
    [InlineData("https://example.com/docs", "fr-FR", "https://example.com/docs/ReleaseNotes.md")]
    public void CreateReleaseNotesUrl_表示言語_日本語なら日本語版でそれ以外は英語版を返す(string baseUrl, string cultureName, string expected)
    {
        var url = AppAboutInfo.CreateReleaseNotesUrl(baseUrl, CultureInfo.GetCultureInfo(cultureName));

        url.ShouldBe(expected);
    }

    /// <summary>
    /// 「リリースノート」で開く URL が、このアプリのリポジトリの docs フォルダーのファイルを指すことを検証します。
    /// </summary>
    [Theory]
    [InlineData("ja-JP", "https://github.com/SystemAzmax/KotoList/blob/master/docs/ReleaseNotes_ja.md")]
    [InlineData("en-US", "https://github.com/SystemAzmax/KotoList/blob/master/docs/ReleaseNotes.md")]
    public void DocumentsBaseUrl_リポジトリのdocsフォルダー_リリースノートを指す(string cultureName, string expected)
    {
        var url = AppAboutInfo.CreateReleaseNotesUrl(AppAboutInfo.DOCUMENTS_BASE_URL, CultureInfo.GetCultureInfo(cultureName));

        url.ShouldBe(expected);
    }

    /// <summary>
    /// 「ほかのアプリ」で開く URL が、日本語なら開発者のサイト、それ以外ならストアの発行元の一覧になることを検証します。
    /// 発行元の名前の日本語は、URL に使える形に直します。
    /// </summary>
    [Theory]
    [InlineData("ja-JP", "https://systemazmax.com/apps/")]
    [InlineData("en-US", "https://apps.microsoft.com/search/publisher?name=%E3%81%82%E3%81%9A%E3%81%BE%E5%B1%8B")]
    [InlineData("fr-FR", "https://apps.microsoft.com/search/publisher?name=%E3%81%82%E3%81%9A%E3%81%BE%E5%B1%8B")]
    public void CreateMoreAppsUrl_表示言語_日本語なら開発者のサイトでそれ以外はストアの一覧を返す(string cultureName, string expected)
    {
        var url = AppAboutInfo.CreateMoreAppsUrl(
            AppAboutInfo.APP_LIST_URL,
            AppAboutInfo.STORE_PUBLISHER_NAME,
            CultureInfo.GetCultureInfo(cultureName));

        url.ShouldBe(expected);
    }

    /// <summary>
    /// 「アプリを評価する」で開く URL が、このアプリのストア ID の評価の画面を指すことを検証します。
    /// </summary>
    [Fact]
    public void CreateStoreReviewUrl_このアプリのストアID_評価とレビューの画面を指す()
    {
        var url = AppAboutInfo.CreateStoreReviewUrl(AppAboutInfo.STORE_ID);

        url.ShouldBe("ms-windows-store://review/?ProductId=9NQ5PCX50XZ7");
    }
}
