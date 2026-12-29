using System.Text.Encodings.Web;
using System.Text.Json;

namespace KotoList.Mcp;

/// <summary>AI のアプリに、ことリストの MCP サーバーを登録するための文字列（設定画面でコピーする。設計メモ 4 章）。</summary>
public static class McpRegistration
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Claude Code に登録するコマンド。</summary>
    /// <param name="alias">アプリ実行エイリアス（拡張子なし）。登録する名前にも使う。</param>
    public static string CreateClaudeCodeCommand(string alias) => $"claude mcp add --scope user {alias} -- {alias} mcp";

    /// <summary>設定ファイルで登録する AI のアプリ（Claude Desktop など）に書く JSON。</summary>
    /// <param name="alias">アプリ実行エイリアス（拡張子なし）。登録する名前にも使う。</param>
    public static string CreateConfigJson(string alias) => JsonSerializer.Serialize(
        new { mcpServers = new Dictionary<string, object> { [alias] = new { command = alias, args = new[] { "mcp" } } } },
        JsonOptions);
}
