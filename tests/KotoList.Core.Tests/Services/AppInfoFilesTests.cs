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
