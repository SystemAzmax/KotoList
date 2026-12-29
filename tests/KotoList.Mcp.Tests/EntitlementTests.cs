using System.Text.Json;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace KotoList.Mcp.Tests;

/// <summary>書くツールの利用の判定（設計メモ 6 章）。</summary>
public class EntitlementTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<AiToolsLicenseState> CannotWrite => [AiToolsLicenseState.NotLicensed, AiToolsLicenseState.Unknown];

    [Theory]
    [MemberData(nameof(CannotWrite))]
    public async Task 使えないときと確かめられないとき_書くツールはどれも理由を伝え何も変えない(AiToolsLicenseState state)
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a", isDefault: true);
        var task = await test.AddTaskAsync(list, "資料", "a");
        var before = await SnapshotAsync(test);
        test.Entitlement.GetLicenseAsync().Returns(state);
        var expected = state == AiToolsLicenseState.Unknown ? Messages.LicenseUnknown : Messages.NotLicensed;

        // 正しい引数で呼ぶ。書くツールを足したら、ここにも足す
        var calls = new Dictionary<string, object>
        {
            ["create_task"] = new { title = "牛乳" },
            ["update_task"] = new { taskId = task.Id.ToString(), title = "変えた" },
            ["set_task_completed"] = new { taskId = task.Id.ToString(), completed = true },
            ["add_step"] = new { taskId = task.Id.ToString(), title = "下書き" },
            ["update_step"] = new { stepId = Guid.NewGuid().ToString(), title = "清書" },
            ["create_list"] = new { name = "買い物" },
            ["rename_list"] = new { listId = list.Id.ToString(), name = "変えた" },
        };
        (await test.Client.ListToolsAsync(cancellationToken: Ct))
            .Where(t => t.ProtocolTool.Annotations?.ReadOnlyHint != true).Select(t => t.Name)
            .ShouldBe(calls.Keys, ignoreOrder: true);
        foreach (var (tool, arguments) in calls)
        {
            (await test.CallErrorAsync(tool, arguments)).ShouldBe(expected, tool);
        }

        (await SnapshotAsync(test)).ShouldBe(before);
    }

    [Fact]
    public async Task 読むツールは_判定を通さずに使える()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a", isDefault: true);
        var task = await test.AddTaskAsync(list, "資料", "a");
        test.Entitlement.GetLicenseAsync().Returns(AiToolsLicenseState.NotLicensed);
        test.Entitlement.ClearReceivedCalls();

        await test.CallJsonAsync("list_lists");
        await test.CallJsonAsync("list_tasks", new { listId = list.Id.ToString() });
        await test.CallJsonAsync("search_tasks", new { query = "資料" });
        await test.CallJsonAsync("get_task", new { taskId = task.Id.ToString() });

        await test.Entitlement.DidNotReceive().GetLicenseAsync();
    }

    [Fact]
    public async Task 判定は呼ばれるたびに行い_つないだまま切り替わる()
    {
        await using var test = await McpTestServer.StartAsync();
        test.Entitlement.GetLicenseAsync().Returns(AiToolsLicenseState.NotLicensed);
        (await test.CallErrorAsync("create_list", new { name = "買い物" })).ShouldBe(Messages.NotLicensed);

        test.Entitlement.GetLicenseAsync().Returns(AiToolsLicenseState.Licensed);
        await test.CallJsonAsync("create_list", new { name = "買い物" });

        test.Entitlement.GetLicenseAsync().Returns(AiToolsLicenseState.NotLicensed);
        (await test.CallErrorAsync("create_list", new { name = "仕事" })).ShouldBe(Messages.NotLicensed);
    }

    [Fact]
    public async Task 判定で例外が出たら_確かめられなかったと伝える()
    {
        await using var test = await McpTestServer.StartAsync();
        test.Entitlement.GetLicenseAsync().Returns<AiToolsLicenseState>(_ => throw new InvalidOperationException("ストア"));

        (await test.CallErrorAsync("create_list", new { name = "買い物" })).ShouldBe(Messages.LicenseUnknown);
    }

    [Fact]
    public void 登録用の文字列_エイリアスで起動する形になる()
    {
        McpRegistration.CreateClaudeCodeCommand("kotolist").ShouldBe("claude mcp add --scope user kotolist -- kotolist mcp");

        var server = JsonDocument.Parse(McpRegistration.CreateConfigJson("kotolist")).RootElement
            .GetProperty("mcpServers").GetProperty("kotolist");
        server.GetProperty("command").GetString().ShouldBe("kotolist");
        server.GetProperty("args").EnumerateArray().Select(a => a.GetString()).ShouldBe(["mcp"]);
    }

    private static async Task<string> SnapshotAsync(McpTestServer test)
    {
        var lists = await test.App.GetRequiredService<ITaskListRepository>().GetAllAsync(Ct);
        var items = new List<TaskItem>();
        foreach (var list in lists)
        {
            items.AddRange(await test.App.GetRequiredService<ITaskItemRepository>().GetByListAsync(list.Id, Ct));
        }

        return JsonSerializer.Serialize(new { lists, items });
    }
}
