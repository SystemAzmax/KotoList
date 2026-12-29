using System.Text.Json;
using System.Xml.Linq;

namespace KotoList.Mcp.Tests;

/// <summary>Claude Desktop の拡張機能（tools/mcpb/manifest.json）が、実際のサーバーとそろっていること。</summary>
public class McpbManifestTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly JsonElement Manifest =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot, "tools", "mcpb", "manifest.json"))).RootElement;

    [Fact]
    public async Task ツールの名前が_サーバーのツールと同じ()
    {
        await using var test = await McpTestServer.StartAsync();

        var tools = await test.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Manifest.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString())
            .ShouldBe(tools.Select(t => t.Name), ignoreOrder: true);
    }

    [Fact]
    public void 起動するコマンドが_ストア版のエイリアスと同じ()
    {
        var alias = XDocument.Load(Path.Combine(RepoRoot, "src", "KotoList.WinUI", "Package.appxmanifest"))
            .Descendants().Single(e => e.Name.LocalName == "ExecutionAlias").Attribute("Alias")!.Value;

        var config = Manifest.GetProperty("server").GetProperty("mcp_config");
        $"{config.GetProperty("command").GetString()}.exe".ShouldBe(alias);
        config.GetProperty("args").EnumerateArray().Select(a => a.GetString()).ShouldBe(["mcp"]);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("リポジトリのフォルダーが見つかりません。");
    }
}
