namespace KotoList.Mcp;

/// <summary>MCP サーバーのログのうち、残さなくてよいものを見分ける。</summary>
public static class McpLogFilter
{
    /// <summary>
    /// AI のアプリが接続を閉じたときに、SDK が警告として残す、待ち受け（<c>subscriptions/listen</c>）の取り消しか。
    /// この要求は、取り消されるまで続くのがふつうなので、取り消しは異常ではない。ほかの要求の失敗や、取り消し以外の失敗は残す。
    /// </summary>
    /// <param name="category">ログの分類（SDK のクラスの名前）。</param>
    /// <param name="message">ログの文。</param>
    /// <param name="exception">一緒に記録された例外。</param>
    public static bool IsListenCanceled(string category, string message, Exception? exception) =>
        exception is OperationCanceledException
        && category.StartsWith("ModelContextProtocol.", StringComparison.Ordinal)
        && message.Contains("'subscriptions/listen'", StringComparison.Ordinal);
}
