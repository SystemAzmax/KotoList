using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KotoList.Core.Services;

namespace KotoList.Core.Tests.Services;

/// <summary>
/// 「アプリの情報」のボタンで開くファイルと、アプリ名のリソースを、リポジトリのファイルから検証します。
/// </summary>
/// <remarks>
/// StoreReleaseKit のひな形（AppInfoProviderTests）は、アプリのプロジェクトを参照して出力フォルダーを確かめます。
/// ことリストのアプリは MSIX 専用の WinUI のため、テストからは参照せず、リポジトリのファイルを読んで確かめます。
/// </remarks>
public class AppInfoFilesTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string AppDir => Path.Combine(RepoRoot, "src", "KotoList.WinUI");

    /// <summary>
    /// ライセンス表示のファイルが、決まりの形（BOM 付き UTF-8、CRLF、先頭の題名）になっていることを検証します。
    /// </summary>
    [Fact]
    public void ThirdPartyNotices_アプリのフォルダー_決まりの形で置いてある()
    {
        var path = Path.Combine(AppDir, "ThirdPartyNotices.txt");
        File.Exists(path).ShouldBeTrue($"ファイルがありません: {path}");

        var bytes = File.ReadAllBytes(path);
        bytes.Take(3).ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF }, "BOM 付き UTF-8 にする");

        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        text.ShouldStartWith("ことリスト サードパーティ ソフトウェアのライセンス情報\r\n");
        Regex.IsMatch(text, "(?<!\r)\n").ShouldBeFalse("改行は CRLF にする（メモ帳で開くため）");
    }

    /// <summary>
    /// ライセンス表示の冒頭の一覧と、各節の見出しの番号がそろっていることを検証します。
    /// </summary>
    [Fact]
    public void ThirdPartyNotices_冒頭の一覧と節_番号がそろっている()
    {
        var lines = File.ReadAllLines(Path.Combine(AppDir, "ThirdPartyNotices.txt"));
        const string rule = "================================================================================";

        // 冒頭の一覧（「  1. 」「 10. 」の形）と、区切り線に挟まれた節の見出し（「1. 」の形）
        var listed = lines.TakeWhile(l => !l.StartsWith("付録として", StringComparison.Ordinal))
            .Select(l => Regex.Match(l, @"^\s{1,2}(\d+)\. ")).Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value)).ToList();
        var sections = lines.Select((l, i) => (Line: l, Index: i))
            .Where(x => x.Index > 0 && lines[x.Index - 1] == rule && x.Index + 1 < lines.Length && lines[x.Index + 1] == rule)
            .Select(x => Regex.Match(x.Line, @"^(\d+)\. ")).Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value)).ToList();

        listed.ShouldNotBeEmpty();
        listed.ShouldBe(Enumerable.Range(1, listed.Count).ToList());
        sections.ShouldBe(listed);
    }

    /// <summary>
    /// ライセンス表示のファイルが、アプリと一緒に配布される（出力フォルダーとパッケージに入る）ことを検証します。
    /// </summary>
    [Fact]
    public void ThirdPartyNotices_アプリのプロジェクト_コンテンツとして出力する()
    {
        var project = XDocument.Load(Path.Combine(AppDir, "KotoList.WinUI.csproj"));

        project.Descendants("Content")
            .Any(e => (string?)e.Attribute("Include") == "ThirdPartyNotices.txt"
                && (string?)e.Attribute("CopyToOutputDirectory") == "PreserveNewest")
            .ShouldBeTrue();
    }

    /// <summary>
    /// 「使い方」で開く使い方ガイドが、日本語版と英語版ともリポジトリの docs フォルダーにあることを検証します。
    /// </summary>
    [Theory]
    [InlineData("UserGuide.md")]
    [InlineData("UserGuide_ja.md")]
    public void UserGuide_docsフォルダー_ガイドがある(string fileName)
    {
        File.Exists(Path.Combine(RepoRoot, "docs", fileName)).ShouldBeTrue();
    }

    /// <summary>
    /// 「リリースノート」で開くファイルが、日本語版と英語版ともリポジトリの docs フォルダーにあり、
    /// 同じバージョンが同じ順に並んでいることを検証します。
    /// </summary>
    [Fact]
    public void ReleaseNotes_docsフォルダー_日本語版と英語版のバージョンがそろっている()
    {
        var english = ReleaseNotesVersions("ReleaseNotes.md");
        var japanese = ReleaseNotesVersions("ReleaseNotes_ja.md");

        english.ShouldNotBeEmpty();
        japanese.ShouldBe(english);
    }

    /// <summary>
    /// アプリのバージョンの節が、リリースノートにあることを検証します。バージョンだけを上げて、リリースノートを書き忘れることを防ぎます。
    /// </summary>
    [Fact]
    public void ReleaseNotes_アプリのバージョン_節がある()
    {
        var version = Version.Parse(LoadManifest("Package.appxmanifest").Descendants()
            .Single(e => e.Name.LocalName == "Identity").Attribute("Version")!.Value);

        ReleaseNotesVersions("ReleaseNotes.md").ShouldContain($"## {version.ToString(3)}");
    }

    /// <summary>
    /// 画面の文字列が、日本語と英語の両方にあり、埋め込む値（{0} など）もそろっていることを検証します。
    /// </summary>
    [Fact]
    public void Resources_日本語と英語_名前と埋め込む値がそろっている()
    {
        var japanese = LoadStrings("ja-JP");
        var english = LoadStrings("en-US");

        english.Keys.Order(StringComparer.Ordinal).ShouldBe(japanese.Keys.Order(StringComparer.Ordinal));
        japanese.Keys.Where(k => !Placeholders(japanese[k]).SequenceEqual(Placeholders(english[k]))).ShouldBeEmpty();
    }

    /// <summary>
    /// 「ほかのアプリ」で開くストアの一覧の発行元の名前が、マニフェストの発行元の表示名と同じであることを検証します。
    /// </summary>
    [Fact]
    public void StorePublisherName_マニフェスト_発行元の表示名と同じ()
    {
        LoadManifest("Package.appxmanifest").Descendants()
            .Single(e => e.Name.LocalName == "PublisherDisplayName").Value
            .ShouldBe(AppAboutInfo.STORE_PUBLISHER_NAME);
    }

    /// <summary>
    /// パッケージのリソースのアプリ名（スタートメニューの名前）が、<see cref="AppDisplayName"/> と同じであることを検証します。
    /// </summary>
    [Theory]
    [InlineData("ja-JP", AppDisplayName.JAPANESE)]
    [InlineData("en-US", AppDisplayName.ENGLISH)]
    public void AppDisplayName_リソース_AppDisplayNameと同じ(string language, string expected)
    {
        var resw = XDocument.Load(Path.Combine(AppDir, "Strings", language, "Resources.resw"));
        var value = resw.Root!.Elements("data")
            .Single(e => (string?)e.Attribute("name") == "AppDisplayName")
            .Element("value")!.Value;

        value.ShouldBe(expected);
    }

    /// <summary>
    /// Debug 用のマニフェストが、ストア版のマニフェストと決まった 4 か所（パッケージ名、表示名、通知の GUID、アプリ実行エイリアス）だけ違うことを検証します。
    /// </summary>
    /// <remarks>
    /// Debug 用は、ストア版と同じ PC に入れておけるように別のアプリとして登録するためのもの。
    /// ストア版のマニフェストだけを変えて、Debug 用を直し忘れることを防ぎます。
    /// </remarks>
    [Fact]
    public void DebugManifest_ストア版のマニフェスト_決まった所だけ違う()
    {
        XNamespace foundation = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        var release = LoadManifest("Package.appxmanifest");
        var debug = LoadManifest("Package.Debug.appxmanifest");

        var releaseName = release.Root!.Element(foundation + "Identity")!.Attribute("Name")!.Value;
        var debugName = debug.Root!.Element(foundation + "Identity")!.Attribute("Name")!.Value;
        debugName.ShouldBe(releaseName + ".Dev");

        var releaseClsid = ToastActivatorClsid(release);
        var debugClsid = ToastActivatorClsid(debug);
        debugClsid.ShouldNotBe(releaseClsid);

        var releaseAlias = ExecutionAlias(release);
        var debugAlias = ExecutionAlias(debug);
        releaseAlias.ShouldBe("kotolist.exe");
        debugAlias.ShouldBe("kotolist-dev.exe");

        // 決まった 4 か所をストア版の値に戻すと、ストア版と同じになる
        var normalized = debug.ToString(SaveOptions.DisableFormatting)
            .Replace($"\"{debugName}\"", $"\"{releaseName}\"", StringComparison.Ordinal)
            .Replace("ms-resource:AppDisplayNameDev", "ms-resource:AppDisplayName", StringComparison.Ordinal)
            .Replace(debugClsid, releaseClsid, StringComparison.Ordinal)
            .Replace($"\"{debugAlias}\"", $"\"{releaseAlias}\"", StringComparison.Ordinal);
        normalized.ShouldBe(release.ToString(SaveOptions.DisableFormatting));
    }

    /// <summary>
    /// Debug 用のマニフェストの表示名のリソースが、日本語と英語の両方にあることを検証します。
    /// </summary>
    [Theory]
    [InlineData("ja-JP", "ことリスト (開発版)")]
    [InlineData("en-US", "KotoList (Dev)")]
    public void AppDisplayNameDev_リソース_開発版の名前がある(string language, string expected)
    {
        var resw = XDocument.Load(Path.Combine(AppDir, "Strings", language, "Resources.resw"));
        var value = resw.Root!.Elements("data")
            .Single(e => (string?)e.Attribute("name") == "AppDisplayNameDev")
            .Element("value")!.Value;

        value.ShouldBe(expected);
    }

    /// <summary>
    /// 画面の文字列（resw）を、名前と値の組で返します。
    /// </summary>
    private static Dictionary<string, string> LoadStrings(string language) =>
        XDocument.Load(Path.Combine(AppDir, "Strings", language, "Resources.resw")).Root!.Elements("data")
            .ToDictionary(e => e.Attribute("name")!.Value, e => e.Element("value")!.Value, StringComparer.Ordinal);

    /// <summary>
    /// 文字列に埋め込む値（{0} の形。書式は除く）の番号を、重なりを除いて小さい順に返します。
    /// </summary>
    private static IEnumerable<int> Placeholders(string value) =>
        Regex.Matches(value, @"\{(\d+)[^}]*\}").Select(m => int.Parse(m.Groups[1].Value)).Distinct().Order();

    /// <summary>
    /// マニフェストを、コメントを除いて読み込みます。
    /// </summary>
    private static XDocument LoadManifest(string fileName)
    {
        var document = XDocument.Load(Path.Combine(AppDir, fileName));
        document.DescendantNodes().OfType<XComment>().ToList().ForEach(c => c.Remove());
        return document;
    }

    /// <summary>
    /// 通知から起動するための GUID を返します。2 か所（ToastNotificationActivation と ComServer）が同じ値であることも確かめます。
    /// </summary>
    private static string ToastActivatorClsid(XDocument manifest)
    {
        var activator = manifest.Descendants().Single(e => e.Name.LocalName == "ToastNotificationActivation")
            .Attribute("ToastActivatorCLSID")!.Value;
        var comClass = manifest.Descendants().Single(e => e.Name.LocalName == "Class").Attribute("Id")!.Value;
        comClass.ShouldBe(activator);
        return activator;
    }

    /// <summary>
    /// アプリ実行エイリアス（AI のアプリが MCP サーバーを起動するときの名前）を返します。
    /// </summary>
    private static string ExecutionAlias(XDocument manifest) =>
        manifest.Descendants().Single(e => e.Name.LocalName == "ExecutionAlias").Attribute("Alias")!.Value;

    /// <summary>
    /// リリースノートのバージョンの見出し（「## 1.0.0」の形）を、上から順に返します。
    /// </summary>
    private static List<string> ReleaseNotesVersions(string fileName) =>
        [.. File.ReadLines(Path.Combine(RepoRoot, "docs", fileName))
            .Where(l => l.StartsWith("## ", StringComparison.Ordinal))];

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KotoList.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("リポジトリのフォルダー（KotoList.slnx のあるフォルダー）が見つかりません。");
    }
}
