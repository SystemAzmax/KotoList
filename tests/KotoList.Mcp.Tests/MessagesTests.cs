using System.Globalization;
using System.Resources;

namespace KotoList.Mcp.Tests;

/// <summary>エラーの文が、日本語と英語の両方にそろっていることを確かめる。</summary>
public class MessagesTests
{
    [Fact]
    public void 日本語と英語_同じ名前の文がすべてあり内容は違う()
    {
        var english = Read("KotoList.Mcp.Resources.Messages");
        var japanese = Read("KotoList.Mcp.Resources.MessagesJa");

        english.Keys.Order().ShouldBe(typeof(Messages).GetMembers()
            .Where(m => m.DeclaringType == typeof(Messages) && !m.Name.StartsWith("get_", StringComparison.Ordinal))
            .Select(m => m.Name).Order());
        japanese.Keys.Order().ShouldBe(english.Keys.Order());
        japanese.Keys.ShouldAllBe(name => japanese[name] != english[name]);
    }

    [Theory]
    [InlineData("ja-JP", true)]
    [InlineData("ja", true)]
    [InlineData("en-US", false)]
    [InlineData("fr-FR", false)]
    public void 表示の言語_日本語なら日本語_それ以外は英語(string culture, bool isJapanese)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);

            Messages.ListNotFound.ShouldBe(
                Read(isJapanese ? "KotoList.Mcp.Resources.MessagesJa" : "KotoList.Mcp.Resources.Messages")[nameof(Messages.ListNotFound)]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    // 別の DLL（サテライト アセンブリ）にすると、ストア用のパッケージに入らない。本体の DLL に入っているものだけを読む
    private static Dictionary<string, string> Read(string baseName) =>
        new ResourceManager(baseName, typeof(Messages).Assembly)
            .GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(e => (string)e.Key, e => (string)e.Value!);
}
