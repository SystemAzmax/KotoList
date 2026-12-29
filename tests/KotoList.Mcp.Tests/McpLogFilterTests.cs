using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace KotoList.Mcp.Tests;

/// <summary>接続を終えるときの取り消しだけを、ログから除く（<see cref="McpLogFilter"/>）。</summary>
public class McpLogFilterTests
{
    private const string Category = "ModelContextProtocol.Server.McpServer";
    private const string Listen = "Server (kotolist 1.2.0), Client (x 1) method 'subscriptions/listen' request handler failed in 103ms.";

    [Fact]
    public async Task 待ち受けたまま接続を閉じたときにSDKが残す警告は_すべて除く対象になる()
    {
        var test = await McpTestServer.StartAsync();
        var listening = test.Client.SendRequestAsync(
            new JsonRpcRequest
            {
                Method = "subscriptions/listen",
                Params = new JsonObject { ["notifications"] = new JsonObject { ["toolsListChanged"] = true } },
            },
            TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        listening.IsCompleted.ShouldBeFalse();

        await test.DisposeAsync();
        await Should.ThrowAsync<Exception>(() => listening);

        test.Logs.Entries.ShouldNotBeEmpty();
        foreach (var (category, message, exception) in test.Logs.Entries)
        {
            McpLogFilter.IsListenCanceled(category, message, exception).ShouldBeTrue($"{category}: {message} {exception}");
        }
    }

    [Fact]
    public void ほかの警告は残す()
    {
        McpLogFilter.IsListenCanceled(Category, Listen, new OperationCanceledException()).ShouldBeTrue();

        McpLogFilter.IsListenCanceled(Category, Listen, new IOException()).ShouldBeFalse();
        McpLogFilter.IsListenCanceled(Category, Listen, null).ShouldBeFalse();
        McpLogFilter.IsListenCanceled(Category, Listen.Replace("subscriptions/listen", "tools/call"), new OperationCanceledException()).ShouldBeFalse();
        McpLogFilter.IsListenCanceled("KotoList.Mcp.Tools.WriteTools", Listen, new OperationCanceledException()).ShouldBeFalse();
    }
}
