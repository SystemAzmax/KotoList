using System.Text.Json;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using KotoList.Data.Local;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace KotoList.Mcp.Tests;

/// <summary>書くツールを、MCP のクライアントから呼び、アプリの側から読んで確かめる。</summary>
public class WriteToolsTests
{
    private static readonly DateOnly Today = new(2026, 12, 29);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ツールの印_前の内容が消えるものだけ破壊的とする()
    {
        await using var test = await McpTestServer.StartAsync();

        var tools = (await test.Client.ListToolsAsync(cancellationToken: Ct)).Select(t => t.ProtocolTool)
            .Where(t => t.Annotations!.ReadOnlyHint == false).ToList();

        tools.Where(t => t.Annotations!.DestructiveHint == true).Select(t => t.Name).Order()
            .ShouldBe(["rename_list", "update_step", "update_task"]);
        tools.Where(t => t.Annotations!.IdempotentHint == true).Select(t => t.Name).Order()
            .ShouldBe(["rename_list", "set_task_completed", "update_step", "update_task"]);

        var create = tools.Single(t => t.Name == "create_task").InputSchema;
        create.GetProperty("required").EnumerateArray().Select(p => p.GetString()).ShouldBe(["title"]);
        create.GetProperty("properties").GetProperty("recurrence").GetRawText().ShouldContain("\"weekly\"");
        create.GetProperty("properties").GetProperty("recurrence").GetRawText().ShouldContain("\"monday\"");
        tools.Single(t => t.Name == "update_task").InputSchema.GetProperty("properties").GetProperty("clear").GetRawText()
            .ShouldContain("\"reminderAt\"");
    }

    [Fact]
    public async Task create_task_題名だけなら既定のリストの末尾に入る()
    {
        await using var test = await McpTestServer.StartAsync();
        await test.AddListAsync("仕事", "a");
        var home = await test.AddListAsync("タスク", "b", isDefault: true);
        var first = await test.AddTaskAsync(home, "先にある", "V");

        var task = (await test.CallJsonAsync("create_task", new { title = " 牛乳 🥛 " })).GetProperty("task");

        task.GetProperty("title").GetString().ShouldBe("牛乳 🥛");
        task.GetProperty("listName").GetString().ShouldBe("タスク");
        var saved = await GetAsync(test, task);
        saved.ListId.ShouldBe(home.Id);
        string.CompareOrdinal(saved.SortKey, first.SortKey).ShouldBeGreaterThan(0);
        (saved.DueDate, saved.ReminderAt, saved.Recurrence, saved.MyDayDate, saved.IsImportant).ShouldBe((null, null, null, null, false));
    }

    [Fact]
    public async Task create_task_すべての項目を保存し_通知を予約する()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");

        var task = (await test.CallJsonAsync("create_task", new
        {
            title = "定例",
            listId = list.Id.ToString(),
            note = "1 行目\n2 行目",
            dueDate = "2027-01-04",
            reminderAt = "2027-01-04T09:00+09:00",
            important = true,
            myDay = true,
            recurrence = new { frequency = "weekly", interval = 2, daysOfWeek = new[] { "monday", "friday" } },
            steps = new[] { "資料", "予約" },
        })).GetProperty("task");

        var saved = await GetAsync(test, task);
        saved.Note.ShouldBe("1 行目\n2 行目");
        saved.DueDate.ShouldBe(new DateOnly(2027, 1, 4));
        saved.ReminderAt.ShouldBe(new DateTimeOffset(2027, 1, 4, 0, 0, 0, TimeSpan.Zero));
        saved.IsImportant.ShouldBeTrue();
        saved.MyDayDate.ShouldBe(Today);
        saved.Recurrence.ShouldBe(new RecurrenceRule(RecurrenceFrequency.Weekly, 2, DaysOfWeek.Monday | DaysOfWeek.Friday));
        task.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("title").GetString()).ShouldBe(["資料", "予約"]);
        await test.Reminders.Received(1).ScheduleAsync(Arg.Is<TaskItem>(t => t.Id == saved.Id));
    }

    [Fact]
    public async Task リマインダーに時差が無ければ_このPCの時刻とみなす()
    {
        await using var test = await McpTestServer.StartAsync();
        await test.AddListAsync("タスク", "a", isDefault: true);

        var task = (await test.CallJsonAsync("create_task", new { title = "電話", reminderAt = "2027-01-04T09:00" })).GetProperty("task");

        (await GetAsync(test, task)).ReminderAt.ShouldBe(new DateTimeOffset(new DateTime(2027, 1, 4, 9, 0, 0, DateTimeKind.Local)));
    }

    [Fact]
    public async Task create_task_正しくない指定_理由を伝えて何も作らない()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("タスク", "a", isDefault: true);
        var invalidRecurrence = Messages.InvalidRecurrence(999);

        (await test.CallErrorAsync("create_task", new { title = "  " })).ShouldBe(Messages.EmptyText);
        (await test.CallErrorAsync("create_task", new { title = "A", steps = new[] { "a", "" } })).ShouldBe(Messages.EmptyText);
        (await test.CallErrorAsync("create_task", new { title = "A", listId = "仕事" })).ShouldBe(Messages.ListNotFound);
        (await test.CallErrorAsync("create_task", new { title = "A", listId = Guid.NewGuid().ToString() })).ShouldBe(Messages.ListNotFound);
        (await test.CallErrorAsync("create_task", new { title = "A", reminderAt = "明日の朝" })).ShouldBe(Messages.InvalidReminder);
        (await test.CallErrorAsync("create_task", new { title = "A", reminderAt = "2027-01-04" })).ShouldBe(Messages.InvalidReminder);
        (await test.CallErrorAsync("create_task", new { title = "A", reminderAt = "2026-12-01T09:00" })).ShouldBe(Messages.ReminderInPast);
        (await test.CallErrorAsync("create_task", new { title = "A", dueDate = "明日" })).ShouldBe(Messages.InvalidArguments);
        (await test.CallErrorAsync("create_task", new { title = "A", recurrence = new { frequency = "daily", interval = 0 } })).ShouldBe(invalidRecurrence);
        (await test.CallErrorAsync("create_task", new { title = "A", recurrence = new { frequency = "daily", interval = 1000 } })).ShouldBe(invalidRecurrence);
        (await test.CallErrorAsync("create_task", new { title = "A", recurrence = new { frequency = "daily", daysOfWeek = new[] { "monday" } } }))
            .ShouldBe(invalidRecurrence);

        (await test.App.GetRequiredService<ITaskItemRepository>().GetByListAsync(list.Id, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task update_task_指定した項目だけを変える()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        var other = await test.AddListAsync("家", "b");
        var item = await test.AddTaskAsync(list, "前", "a", t => (t.Note, t.DueDate, t.IsImportant) = ("メモ", Today, true));

        await test.CallJsonAsync("update_task", new { taskId = item.Id.ToString(), title = "後", listId = other.Id.ToString(), myDay = true });

        var saved = await GetAsync(test, item.Id);
        (saved.Title, saved.ListId, saved.MyDayDate).ShouldBe(("後", other.Id, Today));
        (saved.Note, saved.DueDate, saved.IsImportant).ShouldBe(("メモ", Today, true));
    }

    [Fact]
    public async Task update_task_項目を消す_期限を消すと繰り返しも外れたことを伝える()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        var item = await test.AddTaskAsync(list, "A", "a", t =>
        {
            (t.Note, t.DueDate, t.ReminderAt) = ("メモ", Today, test.Clock.UtcNow.AddDays(1));
            t.Recurrence = new RecurrenceRule(RecurrenceFrequency.Daily);
        });

        var result = await test.CallJsonAsync(
            "update_task", new { taskId = item.Id.ToString(), clear = new[] { "note", "dueDate", "reminderAt" } });

        result.GetProperty("recurrenceRemoved").GetBoolean().ShouldBeTrue();
        var saved = await GetAsync(test, item.Id);
        (saved.Note, saved.DueDate, saved.ReminderAt, saved.Recurrence).ShouldBe((null, null, null, null));
        await test.Reminders.Received(1).CancelAsync(item.Id);
    }

    [Fact]
    public async Task update_task_正しくない指定_理由を伝えて何も変えない()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        var item = await test.AddTaskAsync(list, "A", "a", t => (t.Note, t.DueDate) = ("メモ", Today));
        var id = item.Id.ToString();

        (await test.CallErrorAsync("update_task", new { taskId = id })).ShouldBe(Messages.NothingToChange);
        (await test.CallErrorAsync("update_task", new { taskId = id, clear = Array.Empty<string>() })).ShouldBe(Messages.NothingToChange);
        (await test.CallErrorAsync("update_task", new { taskId = id, title = "" })).ShouldBe(Messages.EmptyText);
        (await test.CallErrorAsync("update_task", new { taskId = id, note = "B", clear = new[] { "note" } })).ShouldBe(Messages.SetAndClear);
        (await test.CallErrorAsync("update_task", new { taskId = id, recurrence = new { frequency = "daily" }, clear = new[] { "dueDate" } }))
            .ShouldBe(Messages.SetAndClear);
        (await test.CallErrorAsync("update_task", new { taskId = id, clear = new[] { "title" } })).ShouldBe(Messages.InvalidArguments);
        (await test.CallErrorAsync("update_task", new { taskId = id, title = "B", listId = Guid.NewGuid().ToString() })).ShouldBe(Messages.ListNotFound);
        (await test.CallErrorAsync("update_task", new { taskId = Guid.NewGuid().ToString(), title = "B" })).ShouldBe(Messages.TaskNotFound);

        var saved = await GetAsync(test, item.Id);
        (saved.Title, saved.Note, saved.DueDate, saved.ListId, saved.UpdatedAt).ShouldBe(("A", "メモ", Today, list.Id, item.UpdatedAt));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task set_task_completed_その場に残すかはアプリの設定に合わせる(bool movesImmediately, bool stays)
    {
        await using var test = await McpTestServer.StartAsync();
        test.Settings.MoveCompletedTasksImmediately.Returns(movesImmediately);
        var item = await test.AddTaskAsync(await test.AddListAsync("仕事", "a"), "A", "a");

        var result = await test.CallJsonAsync("set_task_completed", new { taskId = item.Id.ToString(), completed = true });

        result.TryGetProperty("nextOccurrence", out _).ShouldBeFalse();
        var saved = await GetAsync(test, item.Id);
        (saved.IsCompleted, saved.StaysInPlace, saved.CompletedAt).ShouldBe((true, stays, test.Clock.UtcNow));

        await test.CallJsonAsync("set_task_completed", new { taskId = item.Id.ToString(), completed = false });
        (await GetAsync(test, item.Id)).IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task set_task_completed_その場に残したら伝え_頼まれたら完了済みに移す()
    {
        await using var test = await McpTestServer.StartAsync();
        test.Settings.MoveCompletedTasksImmediately.Returns(false);
        var list = await test.AddListAsync("仕事", "a");
        var a = await test.AddTaskAsync(list, "A", "a");
        var b = await test.AddTaskAsync(list, "B", "b");

        var stayed = await test.CallJsonAsync("set_task_completed", new { taskId = a.Id.ToString(), completed = true });
        stayed.GetProperty("task").GetProperty("staysInPlace").GetBoolean().ShouldBeTrue();

        // もう完了していて、その場に残っているタスクと、未完了のタスク
        foreach (var id in new[] { a.Id, b.Id })
        {
            var moved = await test.CallJsonAsync("set_task_completed", new { taskId = id.ToString(), completed = true, moveToCompleted = true });
            moved.GetProperty("task").TryGetProperty("staysInPlace", out _).ShouldBeFalse();
            var saved = await GetAsync(test, id);
            (saved.IsCompleted, saved.StaysInPlace).ShouldBe((true, false));
        }

        // 未完了に戻すときは、移す指定があっても変わらない
        await test.CallJsonAsync("set_task_completed", new { taskId = a.Id.ToString(), completed = false, moveToCompleted = true });
        (await GetAsync(test, a.Id)).IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task set_task_completed_繰り返しは次の回を返し_アプリと同時に完了しても次の回は1件だけ()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a");
        var item = await test.AddTaskAsync(list, "毎日", "a", t => (t.DueDate, t.Recurrence) = (Today, new RecurrenceRule(RecurrenceFrequency.Daily)));
        var args = new { taskId = item.Id.ToString(), completed = true };

        var byTool = test.CallJsonAsync("set_task_completed", args);
        var byApp = test.App.GetRequiredService<TaskService>().SetCompletedAsync(item.Id, true, Ct);
        var returned = (await byTool).TryGetProperty("nextOccurrence", out var next);

        // 次の回を作ったのは、どちらか一方だけ
        returned.ShouldBe(await byApp is null);
        if (returned)
        {
            next.GetProperty("dueDate").GetString().ShouldBe("2026-12-30");
        }

        await test.CallJsonAsync("set_task_completed", args);
        var all = await test.App.GetRequiredService<ITaskItemRepository>().GetByListAsync(list.Id, Ct);
        all.Count.ShouldBe(2);
        all.Single(t => !t.IsCompleted).DueDate.ShouldBe(Today.AddDays(1));
    }

    [Fact]
    public async Task ステップを足して_題名と完了を変える()
    {
        await using var test = await McpTestServer.StartAsync();
        var item = await test.AddTaskAsync(await test.AddListAsync("仕事", "a"), "A", "a");

        await test.CallJsonAsync("add_step", new { taskId = item.Id.ToString(), title = "1" });
        var steps = Steps(await test.CallJsonAsync("add_step", new { taskId = item.Id.ToString(), title = "2" }));
        steps.Select(s => s.Title).ShouldBe(["1", "2"]);

        var stepId = steps[0].Id.ToString();
        Steps(await test.CallJsonAsync("update_step", new { stepId, completed = true })).ShouldBe([steps[0] with { Completed = true }, steps[1]]);
        Steps(await test.CallJsonAsync("update_step", new { stepId, title = "1 改" }))[0].ShouldBe((steps[0].Id, "1 改", true));

        (await test.CallErrorAsync("add_step", new { taskId = Guid.NewGuid().ToString(), title = "3" })).ShouldBe(Messages.TaskNotFound);
        (await test.CallErrorAsync("add_step", new { taskId = item.Id.ToString(), title = " " })).ShouldBe(Messages.EmptyText);
        (await test.CallErrorAsync("update_step", new { stepId })).ShouldBe(Messages.NothingToChange);
        (await test.CallErrorAsync("update_step", new { stepId = Guid.NewGuid().ToString(), completed = true })).ShouldBe(Messages.StepNotFound);
    }

    [Fact]
    public async Task リストを末尾に作り_名前を変える()
    {
        await using var test = await McpTestServer.StartAsync();
        var home = await test.AddListAsync("タスク", "V", isDefault: true);
        await test.AddTaskAsync(home, "A", "a");

        var created = (await test.CallJsonAsync("create_list", new { name = "買い物" })).GetProperty("list");
        var renamed = (await test.CallJsonAsync("rename_list", new { listId = home.Id.ToString(), name = "やること" })).GetProperty("list");

        created.GetProperty("openTaskCount").GetInt32().ShouldBe(0);
        renamed.GetProperty("openTaskCount").GetInt32().ShouldBe(1);
        (await test.App.GetRequiredService<ITaskListRepository>().GetAllAsync(Ct)).Select(l => l.Name).ShouldBe(["やること", "買い物"]);
        (await test.CallErrorAsync("create_list", new { name = "" })).ShouldBe(Messages.EmptyText);
        (await test.CallErrorAsync("rename_list", new { listId = Guid.NewGuid().ToString(), name = "A" })).ShouldBe(Messages.ListNotFound);
    }

    [Fact]
    public async Task アプリとMCPサーバーが同じタスクの別の項目を同時に変える_どちらの変更も残る()
    {
        await using var test = await McpTestServer.StartAsync();
        var item = await test.AddTaskAsync(await test.AddListAsync("仕事", "a"), "A", "a");
        var app = test.App.GetRequiredService<TaskService>();

        for (var i = 1; i <= 20; i++)
        {
            await Task.WhenAll(
                test.CallTextAsync("update_task", new { taskId = item.Id.ToString(), note = $"メモ {i}" }),
                app.RenameTaskAsync(item.Id, $"題名 {i}", Ct));

            var saved = await GetAsync(test, item.Id);
            (saved.Note, saved.Title).ShouldBe(($"メモ {i}", $"題名 {i}"));
        }
    }

    [Fact]
    public async Task ほかのプロセスが変更を続けている_待つ時間を過ぎたら何も変えずに伝える()
    {
        await using var test = await McpTestServer.StartAsync(lockTimeout: TimeSpan.FromMilliseconds(100));
        var item = await test.AddTaskAsync(await test.AddListAsync("仕事", "a"), "A", "a");
        var args = new { taskId = item.Id.ToString(), title = "B" };

        using (await test.App.GetRequiredService<IDataLock>().AcquireAsync(Ct))
        {
            (await test.CallErrorAsync("update_task", args)).ShouldBe(Messages.Busy);

            // 読むツールは待たない
            (await test.CallTextAsync("get_task", new { taskId = item.Id.ToString() })).ShouldContain("\"A\"");
        }

        await test.CallTextAsync("update_task", args);
        (await GetAsync(test, item.Id)).Title.ShouldBe("B");
    }

    [Fact]
    public async Task 変えたときだけ_アプリに知らせるためのDataChangedを呼ぶ()
    {
        await using var test = await McpTestServer.StartAsync();
        await test.AddListAsync("タスク", "a", isDefault: true);
        var count = 0;
        test.Server.GetRequiredService<TaskService>().DataChanged += (_, _) => count++;

        await test.CallTextAsync("list_lists");
        await test.CallErrorAsync("create_task", new { title = "" });
        count.ShouldBe(0);

        await test.CallTextAsync("create_task", new { title = "A" });
        count.ShouldBe(1);
    }

    [Fact]
    public async Task create_task_同じリストに同じ題名の未完了のタスクがあれば_作ったうえで伝える()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("買い物", "a", isDefault: true);
        var other = await test.AddListAsync("仕事", "b");
        await test.AddTaskAsync(list, "Milk", "a", t => t.IsCompleted = true);
        await test.AddTaskAsync(other, "Milk", "a");

        // 完了したものと、ほかのリストのものは数えない
        var first = await test.CallJsonAsync("create_task", new { title = "Milk" });
        first.TryGetProperty("sameTitleTaskIds", out _).ShouldBeFalse();

        var second = await test.CallJsonAsync("create_task", new { title = " milk " });
        Ids(second, "sameTitleTaskIds").ShouldBe([first.GetProperty("task").GetProperty("id").GetGuid()]);
        (await test.App.GetRequiredService<ITaskItemRepository>().GetByListAsync(list.Id, Ct)).Count.ShouldBe(3);
    }

    [Fact]
    public async Task 入れる先と同じ名前のリストがほかにある_利用者が選ぶまで何も変えない()
    {
        await using var test = await McpTestServer.StartAsync();
        var first = await test.AddListAsync("買い物", "a", isDefault: true);
        var other = await test.AddListAsync("仕事", "b");
        var item = await test.AddTaskAsync(other, "卵", "a");
        var listId = first.Id.ToString();
        await test.CallJsonAsync("create_task", new { title = "牛乳", listId });

        // AI が一覧を読んだあとで、アプリから同じ名前のリストが足された
        await test.AddListAsync("買い物", "c");
        var expected = Messages.SameNameLists("買い物", 2);
        (await test.CallErrorAsync("create_task", new { title = "パン", listId })).ShouldBe(expected);
        (await test.CallErrorAsync("update_task", new { taskId = item.Id.ToString(), title = "変えた", listId })).ShouldBe(expected);
        (await test.App.GetRequiredService<ITaskItemRepository>().GetByListAsync(first.Id, Ct)).Count.ShouldBe(1);
        (await GetAsync(test, item.Id)).Title.ShouldBe("卵");

        // 利用者が選んだとき、リストの指定が無いとき、今と同じリストのときは断らない
        await test.CallJsonAsync("create_task", new { title = "パン", listId, listConfirmed = true });
        await test.CallJsonAsync("create_task", new { title = "バター" });
        await test.CallJsonAsync("update_task", new { taskId = item.Id.ToString(), listId, listConfirmed = true });
        await test.CallJsonAsync("update_task", new { taskId = item.Id.ToString(), title = "変えた", listId });
        (await test.App.GetRequiredService<ITaskItemRepository>().GetByListAsync(first.Id, Ct)).Count.ShouldBe(4);
    }

    [Fact]
    public async Task create_listとrename_list_同じ名前のリストがあれば_変えたうえで伝える()
    {
        await using var test = await McpTestServer.StartAsync();
        var home = await test.AddListAsync("家", "a");
        var work = await test.AddListAsync("仕事", "b");

        var created = await test.CallJsonAsync("create_list", new { name = "家" });
        Ids(created, "sameNameListIds").ShouldBe([home.Id]);
        var createdId = created.GetProperty("list").GetProperty("id").GetGuid();

        Ids(await test.CallJsonAsync("rename_list", new { listId = work.Id.ToString(), name = "家" }), "sameNameListIds")
            .ShouldBe([home.Id, createdId], ignoreOrder: true);

        // 自分と同じ名前にしても、重なりとはしない
        await test.CallJsonAsync("rename_list", new { listId = work.Id.ToString(), name = "仕事" });
        (await test.CallJsonAsync("rename_list", new { listId = work.Id.ToString(), name = "仕事" }))
            .TryGetProperty("sameNameListIds", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task AIに渡す説明_アプリの日本語の名前と_リストが見つからないときの決まりを伝える()
    {
        await using var test = await McpTestServer.StartAsync();

        test.Client.ServerInstructions.ShouldNotBeNull().ShouldContain("ことリスト");
        foreach (var name in new[] { "今日の予定", "重要", "予定", "すべて", "完了済み" })
        {
            test.Client.ServerInstructions.ShouldContain($"({name})");
        }

        var create = (await test.Client.ListToolsAsync(cancellationToken: Ct)).Single(t => t.Name == "create_task").ProtocolTool;
        create.InputSchema.GetProperty("properties").GetProperty("listId").GetProperty("description").GetString()
            .ShouldNotBeNull().ShouldContain("ask the user");
    }

    private static List<Guid> Ids(JsonElement result, string name) =>
        [.. result.GetProperty(name).EnumerateArray().Select(id => id.GetGuid())];

    private static Task<TaskItem> GetAsync(McpTestServer test, JsonElement task) => GetAsync(test, task.GetProperty("id").GetGuid());

    private static async Task<TaskItem> GetAsync(McpTestServer test, Guid id) =>
        (await test.App.GetRequiredService<ITaskItemRepository>().GetAsync(id, Ct)).ShouldNotBeNull();

    private static List<(Guid Id, string Title, bool Completed)> Steps(JsonElement result) =>
        [.. result.GetProperty("task").GetProperty("steps").EnumerateArray()
            .Select(s => (s.GetProperty("id").GetGuid(), s.GetProperty("title").GetString()!, s.GetProperty("completed").GetBoolean()))];

    [Fact]
    public async Task 長すぎる文と多すぎるステップ_何も変えずに断る()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a", isDefault: true);
        var task = await test.AddTaskAsync(list, "A", "V");
        var id = task.Id.ToString();
        var tooLong = new string('あ', 501);

        (await test.CallErrorAsync("create_task", new { title = tooLong })).ShouldBe(Messages.TextTooLong(500));
        (await test.CallErrorAsync("create_task", new { title = "B", note = new string('a', 10_001) })).ShouldBe(Messages.TextTooLong(10_000));
        (await test.CallErrorAsync("create_task", new { title = "B", steps = Enumerable.Repeat("s", 101).ToArray() })).ShouldBe(Messages.TooManySteps(100));
        (await test.CallErrorAsync("update_task", new { taskId = id, note = new string('a', 10_001) })).ShouldBe(Messages.TextTooLong(10_000));
        (await test.CallErrorAsync("create_list", new { name = tooLong })).ShouldBe(Messages.TextTooLong(500));
        (await test.CallErrorAsync("search_tasks", new { query = tooLong })).ShouldBe(Messages.TextTooLong(500));

        // ちょうど上限までは入る
        var full = (await test.CallJsonAsync("create_task", new
        {
            title = new string('あ', 500),
            note = new string('a', 10_000),
            steps = Enumerable.Repeat("s", 100).ToArray(),
        })).GetProperty("task").GetProperty("id").GetString();
        (await test.CallErrorAsync("add_step", new { taskId = full, title = "s" })).ShouldBe(Messages.TooManySteps(100));
    }
}
