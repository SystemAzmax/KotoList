using System.Globalization;
using System.Resources;

namespace KotoList.Mcp.Tests;

/// <summary>エラーの文が、日本語と英語の両方にそろっていることを確かめる。</summary>
public class MessagesTests
{
    [Fact]
    public void 日本語と英語_同じ名前の文がすべてあり内容は違う()
    {
        var resources = new ResourceManager("KotoList.Mcp.Resources.Messages", typeof(Messages).Assembly);
        var english = Read(resources, CultureInfo.InvariantCulture);
        var japanese = Read(resources, CultureInfo.GetCultureInfo("ja"));

        english.Keys.Order().ShouldBe(typeof(Messages).GetMembers()
            .Where(m => m.DeclaringType == typeof(Messages) && !m.Name.StartsWith("get_", StringComparison.Ordinal))
            .Select(m => m.Name).Order());
        japanese.Keys.Order().ShouldBe(english.Keys.Order());
        japanese.Keys.ShouldAllBe(name => japanese[name] != english[name]);
    }

    private static Dictionary<string, string> Read(ResourceManager resources, CultureInfo culture) =>
        resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(e => (string)e.Key, e => (string)e.Value!);
}
