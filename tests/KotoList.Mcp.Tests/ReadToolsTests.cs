using System.Text.Json;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace KotoList.Mcp.Tests;

/// <summary>読むツールを、MCP のクライアントから呼んで確かめる。</summary>
public class ReadToolsTests
{
    private static readonly DateOnly Today = new(2026, 12, 29);

    [Fact]
    public async Task ツールの一覧_読むツール4つだけに読むだけの印があり_削除するツールは無い()
    {
        await using var test = await McpTestServer.StartAsync();

        var tools = await test.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        tools.Where(t => t.ProtocolTool.Annotations!.ReadOnlyHint == true).Select(t => t.Name).Order()
            .ShouldBe(["get_task", "list_lists", "list_tasks", "search_tasks"]);
        tools.Where(t => t.ProtocolTool.Annotations!.ReadOnlyHint == false).Select(t => t.Name).Order().ShouldBe(
            ["add_step", "create_list", "create_task", "rename_list", "set_task_completed", "update_step", "update_task"]);
        foreach (var tool in tools.Select(t => t.ProtocolTool))
        {
            tool.Description.ShouldNotBeNullOrWhiteSpace();
            tool.Title.ShouldNotBeNullOrWhiteSpace();
            tool.Annotations!.OpenWorldHint.ShouldBe(false);
        }

        var listTasks = tools.Single(t => t.Name == "list_tasks").ProtocolTool.InputSchema.GetProperty("properties");
        listTasks.EnumerateObject().Select(p => p.Name).ShouldBe(["listId", "smartList", "includeCompleted", "limit"]);
        foreach (var kind in new[] { "myDay", "important", "planned", "all", "completed" })
        {
            listTasks.GetProperty("smartList").GetRawText().ShouldContain($"\"{kind}\"");
        }

        test.Client.ServerInfo!.Name.ShouldBe("kotolist");
        test.Client.ServerInfo.Version.ShouldBe("1.2.3");
    }

    [Fact]
    public async Task list_lists_並び順に未完了の件数を付けて返す()
    {
        await using var test = await McpTestServer.StartAsync();
        var work = await test.AddListAsync("仕事", "b");
        var home = await test.AddListAsync("タスク", "a", isDefault: true);
        await test.AddTaskAsync(work, "1", "a");
        await test.AddTaskAsync(work, "2", "b");
        await test.AddTaskAsync(work, "完了", "c", t => t.IsCompleted = true);
        await test.AddTaskAsync(work, "その場に残した完了", "d", t => (t.IsCompleted, t.StaysInPlace) = (true, true));

        var lists = (await test.CallJsonAsync("list_lists")).GetProperty("lists").EnumerateArray().ToList();

        lists.Select(l => l.GetProperty("id").GetGuid()).ShouldBe([home.Id, work.Id]);
        lists.Select(l => l.GetProperty("name").GetString()).ShouldBe(["タスク", "仕事"]);
        lists.Select(l => l.GetProperty("isDefault").GetBoolean()).ShouldBe([true, false]);
        lists.Select(l => l.GetProperty("openTaskCount").GetInt32()).ShouldBe([0, 2]);
    }

    [Fact]
    public async Task list_tasks_リスト_画面と同じ順で返し完了は指定したときだけ()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        await test.AddTaskAsync(list, "完了", "a", t => t.IsCompleted = true);
        await test.AddTaskAsync(list, "その場に残した完了", "b", t => (t.IsCompleted, t.StaysInPlace) = (true, true));
        await test.AddTaskAsync(list, "未完了", "c");

        Titles(await test.CallJsonAsync("list_tasks", new { listId = list.Id.ToString() })).ShouldBe(["未完了"]);
        Titles(await test.CallJsonAsync("list_tasks", new { listId = list.Id.ToString(), includeCompleted = true }))
            .ShouldBe(["その場に残した完了", "未完了", "完了"]);
    }

    [Fact]
    public async Task list_tasks_スマートリスト_それぞれの条件と順で返す()
    {
        await using var test = await McpTestServer.StartAsync();
        var a = await test.AddListAsync("A", "a");
        var b = await test.AddListAsync("B", "b");
        await test.AddTaskAsync(a, "後の期限", "a", t => t.DueDate = Today.AddDays(5));
        await test.AddTaskAsync(b, "先の期限", "b", t => (t.DueDate, t.IsImportant) = (Today, true));
        await test.AddTaskAsync(a, "今日", "c", t => t.MyDayDate = Today);
        await test.AddTaskAsync(a, "昨日の今日の予定", "d", t => t.MyDayDate = Today.AddDays(-1));
        await test.AddTaskAsync(a, "先に完了", "e", t => (t.IsCompleted, t.CompletedAt) = (true, test.Clock.UtcNow.AddHours(-2)));
        await test.AddTaskAsync(a, "後で完了", "f", t => (t.IsCompleted, t.CompletedAt, t.StaysInPlace) = (true, test.Clock.UtcNow, true));

        Task<JsonElement> Get(string kind) => test.CallJsonAsync("list_tasks", new { smartList = kind });
        Titles(await Get("myDay")).ShouldBe(["今日"]);
        Titles(await Get("important")).ShouldBe(["先の期限"]);
        Titles(await Get("planned")).ShouldBe(["先の期限", "後の期限"]);
        Titles(await Get("all")).ShouldBe(["後の期限", "先の期限", "今日", "昨日の今日の予定"]);
        Titles(await Get("completed")).ShouldBe(["後で完了", "先に完了"]);

        var due = (await Get("important")).GetProperty("tasks")[0];
        due.GetProperty("dueDate").GetString().ShouldBe("2026-12-29");
        due.GetProperty("important").GetBoolean().ShouldBeTrue();
        due.GetProperty("myDay").GetBoolean().ShouldBeFalse();
        due.GetProperty("listId").GetGuid().ShouldBe(b.Id);
    }

    [Fact]
    public async Task list_tasks_件数の上限を超えたら残りの件数を返す()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        for (var i = 0; i < 55; i++)
        {
            await test.AddTaskAsync(list, $"{i}", $"a{i:00}");
        }

        var byDefault = await test.CallJsonAsync("list_tasks", new { listId = list.Id.ToString() });
        (Titles(byDefault).Count, byDefault.GetProperty("total").GetInt32(), byDefault.GetProperty("remaining").GetInt32()).ShouldBe((50, 55, 5));

        var all = await test.CallJsonAsync("list_tasks", new { listId = list.Id.ToString(), limit = 100 });
        (Titles(all).Count, all.GetProperty("remaining").GetInt32()).ShouldBe((55, 0));
    }

    [Fact]
    public async Task search_tasks_題名とメモとステップから探し日本語はそのまま返す()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        await test.AddTaskAsync(list, "牛乳を買う 🥛", "a");
        await test.AddTaskAsync(list, "メモにある", "b", t => t.Note = "牛乳も");
        var withStep = await test.AddTaskAsync(list, "ステップにある", "c");
        await test.App.GetRequiredService<ITaskStepRepository>().UpsertAsync(
            new TaskStep { TaskId = withStep.Id, Title = "牛乳", SortKey = "a" }, TestContext.Current.CancellationToken);
        await test.AddTaskAsync(list, "牛乳（完了）", "d", t => t.IsCompleted = true);
        await test.AddTaskAsync(list, "関係ない", "e");

        Titles(await test.CallJsonAsync("search_tasks", new { query = "牛乳" })).ShouldBe(["牛乳を買う 🥛", "メモにある", "ステップにある"]);
        Titles(await test.CallJsonAsync("search_tasks", new { query = "牛乳", includeCompleted = true })).Count.ShouldBe(4);
        (await test.CallTextAsync("search_tasks", new { query = "牛乳" })).ShouldContain("牛乳を買う");
    }

    [Fact]
    public async Task いくつかのリストが混ざる結果には_リストの名前を付ける()
    {
        await using var test = await McpTestServer.StartAsync();
        var a = await test.AddListAsync("仕事", "a");
        var b = await test.AddListAsync("家", "b");
        await test.AddTaskAsync(a, "審査待ち", "a", t => t.MyDayDate = Today);
        await test.AddTaskAsync(b, "審査待ち", "b", t => t.MyDayDate = Today);

        ListNames(await test.CallJsonAsync("search_tasks", new { query = "審査" })).ShouldBe(["仕事", "家"], ignoreOrder: true);
        ListNames(await test.CallJsonAsync("list_tasks", new { smartList = "myDay" })).ShouldBe(["仕事", "家"], ignoreOrder: true);

        // 1 つのリストだけを読むときは、分かっているので付けない
        (await test.CallJsonAsync("list_tasks", new { listId = a.Id.ToString() })).GetProperty("tasks")[0]
            .TryGetProperty("listName", out _).ShouldBeFalse();

        static IEnumerable<string?> ListNames(JsonElement result) =>
            result.GetProperty("tasks").EnumerateArray().Select(t => t.GetProperty("listName").GetString());
    }

    [Fact]
    public async Task search_tasks_完了済みにも該当があれば_件数を伝える()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        await test.AddTaskAsync(list, "報告書", "a", t => t.IsCompleted = true);
        await test.AddTaskAsync(list, "報告書", "b", t => (t.IsCompleted, t.StaysInPlace) = (true, true));

        var open = await test.CallJsonAsync("search_tasks", new { query = "報告書" });
        (Titles(open).Count, open.GetProperty("completedMatches").GetInt32()).ShouldBe((0, 2));

        var all = await test.CallJsonAsync("search_tasks", new { query = "報告書", includeCompleted = true });
        all.TryGetProperty("completedMatches", out _).ShouldBeFalse();
        all.GetProperty("tasks").EnumerateArray().Count(t => t.TryGetProperty("staysInPlace", out _)).ShouldBe(1);

        (await test.CallJsonAsync("search_tasks", new { query = "無い" })).TryGetProperty("completedMatches", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task get_task_すべての項目とステップを返す()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        var reminder = new DateTimeOffset(2026, 12, 30, 0, 30, 0, TimeSpan.Zero);
        var item = await test.AddTaskAsync(list, "報告書", "a", t =>
        {
            t.Note = "1 行目\n2 行目";
            t.DueDate = Today;
            t.MyDayDate = Today;
            t.ReminderAt = reminder;
            t.Recurrence = new(RecurrenceFrequency.Weekly, 2, DaysOfWeek.Monday | DaysOfWeek.Friday);
        });
        var steps = test.App.GetRequiredService<ITaskStepRepository>();
        await steps.UpsertAsync(new TaskStep { TaskId = item.Id, Title = "後", SortKey = "b" }, TestContext.Current.CancellationToken);
        await steps.UpsertAsync(new TaskStep { TaskId = item.Id, Title = "先", SortKey = "a", IsCompleted = true }, TestContext.Current.CancellationToken);

        var task = await test.CallJsonAsync("get_task", new { taskId = item.Id.ToString() });

        task.GetProperty("title").GetString().ShouldBe("報告書");
        task.GetProperty("listName").GetString().ShouldBe("仕事");
        task.GetProperty("note").GetString().ShouldBe("1 行目\n2 行目");
        task.GetProperty("myDay").GetBoolean().ShouldBeTrue();
        task.GetProperty("reminderAt").GetDateTimeOffset().ShouldBe(reminder);
        task.GetProperty("reminderAt").GetDateTimeOffset().Offset.ShouldBe(TimeZoneInfo.Local.GetUtcOffset(reminder));
        task.GetProperty("recurrence").GetProperty("frequency").GetString().ShouldBe("weekly");
        task.GetProperty("recurrence").GetProperty("interval").GetInt32().ShouldBe(2);
        task.GetProperty("recurrence").GetProperty("daysOfWeek").EnumerateArray().Select(d => d.GetString()).ShouldBe(["monday", "friday"]);
        task.GetProperty("steps").EnumerateArray().Select(s => (s.GetProperty("title").GetString(), s.GetProperty("completed").GetBoolean()))
            .ShouldBe([("先", true), ("後", false)]);
        task.TryGetProperty("completedAt", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task 指定の誤り_理由が分かるエラーを返す()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        var id = list.Id.ToString();

        (await test.CallErrorAsync("list_tasks")).ShouldBe(Messages.SpecifyOneList);
        (await test.CallErrorAsync("list_tasks", new { listId = id, smartList = "all" })).ShouldBe(Messages.SpecifyOneList);
        (await test.CallErrorAsync("list_tasks", new { listId = "仕事" })).ShouldBe(Messages.ListNotFound);
        (await test.CallErrorAsync("list_tasks", new { listId = Guid.NewGuid().ToString() })).ShouldBe(Messages.ListNotFound);
        (await test.CallErrorAsync("list_tasks", new { listId = id, limit = 0 })).ShouldBe(Messages.InvalidLimit(1000));
        (await test.CallErrorAsync("list_tasks", new { smartList = "nope" })).ShouldBe(Messages.InvalidArguments);
        (await test.CallErrorAsync("search_tasks", new { query = " " })).ShouldBe(Messages.EmptyQuery);
        (await test.CallErrorAsync("get_task", new { taskId = Guid.NewGuid().ToString() })).ShouldBe(Messages.TaskNotFound);
    }

    private static List<string?> Titles(JsonElement result) =>
        [.. result.GetProperty("tasks").EnumerateArray().Select(t => t.GetProperty("title").GetString())];
}
