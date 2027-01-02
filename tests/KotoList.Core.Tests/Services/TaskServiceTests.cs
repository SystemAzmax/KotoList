using KotoList.Core.Abstractions;
using KotoList.Core.Domain;
using KotoList.Core.Models;
using KotoList.Core.Services;
using NSubstitute;

namespace KotoList.Core.Tests.Services;

public class TaskServiceTests
{
    private readonly ITaskListRepository lists = Substitute.For<ITaskListRepository>();
    private readonly ITaskItemRepository items = Substitute.For<ITaskItemRepository>();
    private readonly ITaskStepRepository steps = Substitute.For<ITaskStepRepository>();
    private readonly IReminderScheduler reminders = Substitute.For<IReminderScheduler>();
    private readonly TestClock clock = new();
    private readonly TaskService service;

    public TaskServiceTests()
    {
        service = new TaskService(lists, items, steps, reminders, clock);
        items.GetByListAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        steps.GetByTaskAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    [Fact]
    public async Task EnsureDefaultList_無ければ既定のリストを作る()
    {
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([]);

        var list = await service.EnsureDefaultListAsync("タスク", TestContext.Current.CancellationToken);

        list.IsDefault.ShouldBeTrue();
        list.Name.ShouldBe("タスク");
        await lists.Received(1).UpsertAsync(list, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EnsureDefaultList_既にあれば作らない()
    {
        var existing = new TaskList { Name = "Tasks", IsDefault = true, SortKey = "V" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([existing]);

        var list = await service.EnsureDefaultListAsync("タスク", TestContext.Current.CancellationToken);

        list.ShouldBeSameAs(existing);
        await lists.DidNotReceive().UpsertAsync(Arg.Any<TaskList>(), Arg.Any<CancellationToken>());
    }

    // ---- まとめて作る・変える（MCP サーバーの書くツール） ----

    [Fact]
    public async Task CompleteAndMove_完了済みでその場に残しているタスクだけを移し_完了日時は変えない()
    {
        var completedAt = clock.UtcNow.AddDays(-1);
        var staying = new TaskItem { Title = "A", IsCompleted = true, CompletedAt = completedAt, StaysInPlace = true };
        var moved = new TaskItem { Title = "B", IsCompleted = true, CompletedAt = completedAt };
        items.GetAsync(staying.Id, Arg.Any<CancellationToken>()).Returns(staying);
        items.GetAsync(moved.Id, Arg.Any<CancellationToken>()).Returns(moved);

        await service.CompleteAndMoveAsync(staying.Id, TestContext.Current.CancellationToken);
        await service.CompleteAndMoveAsync(moved.Id, TestContext.Current.CancellationToken);

        (staying.StaysInPlace, staying.CompletedAt).ShouldBe((false, completedAt));
        await items.Received(1).UpsertAsync(staying, Arg.Any<CancellationToken>());
        await items.DidNotReceive().UpsertAsync(moved, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateTask_繰り返しがあって期限が無ければ今日にし_ステップと一緒に1回で保存する()
    {
        var list = new TaskList { Name = "タスク", IsDefault = true, SortKey = "V" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([list]);
        IReadOnlyList<TaskStep> saved = [];
        await items.AddWithStepsAsync(Arg.Any<TaskItem>(), Arg.Do<IReadOnlyList<TaskStep>>(s => saved = s), Arg.Any<CancellationToken>());

        var item = await service.CreateTaskAsync(
            new TaskDraft(" 掃除 ") { Recurrence = new(RecurrenceFrequency.Daily), Steps = ["床", "窓"], Note = "  " },
            TestContext.Current.CancellationToken);

        (item.Title, item.ListId, item.DueDate, item.Note).ShouldBe(("掃除", list.Id, clock.Today, null));
        saved.Select(s => (s.TaskId, s.Title)).ShouldBe([(item.Id, "床"), (item.Id, "窓")]);
        string.CompareOrdinal(saved[0].SortKey, saved[1].SortKey).ShouldBeLessThan(0);
        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateTask_リストが無ければ作らない()
    {
        await Should.ThrowAsync<KeyNotFoundException>(() => service.CreateTaskAsync(
            new TaskDraft("A") { ListId = Guid.NewGuid() }, TestContext.Current.CancellationToken));

        await items.DidNotReceive().AddWithStepsAsync(Arg.Any<TaskItem>(), Arg.Any<IReadOnlyList<TaskStep>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EditTask_指定した項目だけを1回で保存する()
    {
        var item = new TaskItem { Title = "A", Note = "メモ", DueDate = clock.Today, Recurrence = new(RecurrenceFrequency.Daily) };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.EditTaskAsync(
            item.Id, new TaskEdit { Title = "B", IsImportant = true, Clear = TaskClearFields.DueDate }, TestContext.Current.CancellationToken);

        (item.Title, item.IsImportant, item.Note, item.DueDate, item.Recurrence).ShouldBe(("B", true, "メモ", null, null));
        await items.Received(1).UpsertAsync(item, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddStep_タスクが無ければ足さない()
    {
        await Should.ThrowAsync<KeyNotFoundException>(() => service.AddStepAsync(Guid.NewGuid(), "A", TestContext.Current.CancellationToken));

        await steps.DidNotReceive().UpsertAsync(Arg.Any<TaskStep>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ほかのプロセスとの排他が取れなければ_読みも書きもせず_次の操作は行える()
    {
        var item = new TaskItem { Title = "A" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        var dataLock = Substitute.For<IDataLock>();
        dataLock.AcquireAsync(Arg.Any<CancellationToken>()).Returns(
            _ => Task.FromException<IDisposable>(new DataLockTimeoutException(TimeSpan.Zero, null)),
            _ => Task.FromResult(Substitute.For<IDisposable>()));
        var locked = new TaskService(lists, items, steps, reminders, clock, dataLock);

        await Should.ThrowAsync<DataLockTimeoutException>(() => locked.SetImportantAsync(item.Id, true, TestContext.Current.CancellationToken));
        await items.DidNotReceive().GetAsync(item.Id, Arg.Any<CancellationToken>());

        (await locked.SetImportantAsync(item.Id, true, TestContext.Current.CancellationToken)).IsImportant.ShouldBeTrue();
    }

    // ---- 同期の「変えたとき」（同期の形式 4 章） ----

    [Fact]
    public async Task 変える操作が終わると_DataChangedを呼ぶ()
    {
        var item = new TaskItem { Title = "牛乳" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        var list = new TaskList { Name = "タスク", IsDefault = true };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([list]);
        var count = 0;
        service.DataChanged += (_, _) => count++;

        await service.SetImportantAsync(item.Id, true, TestContext.Current.CancellationToken);
        await service.AddTaskAsync(list.Id, "卵", ct: TestContext.Current.CancellationToken);

        count.ShouldBe(2);
    }

    [Fact]
    public async Task LimitWaiting_決めている間だけ_残りの時間をロックに渡し_過ぎたら_0_にする()
    {
        var waits = new List<TimeSpan?>();
        var dataLock = Substitute.For<IDataLock>();
        dataLock.AcquireAsync(Arg.Any<CancellationToken>(), Arg.Any<TimeSpan?>()).Returns(c =>
        {
            waits.Add(c.ArgAt<TimeSpan?>(1));
            return Substitute.For<IDisposable>();
        });
        var limited = new TaskService(lists, items, steps, reminders, clock, dataLock);

        await DeleteAsync();
        using (limited.LimitWaiting(TimeSpan.FromMinutes(2)))
        {
            await DeleteAsync();
            using (limited.LimitWaiting(TimeSpan.FromMinutes(1)))
            {
                await DeleteAsync();
            }

            using (limited.LimitWaiting(TimeSpan.Zero))
            {
                await DeleteAsync();
            }

            await DeleteAsync();
        }

        await DeleteAsync();

        waits.Count.ShouldBe(6);
        waits[0].ShouldBeNull();
        waits[1]!.Value.ShouldBeInRange(TimeSpan.FromSeconds(61), TimeSpan.FromMinutes(2));
        waits[2]!.Value.ShouldBeInRange(TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
        waits[3].ShouldBe(TimeSpan.Zero);
        waits[4]!.Value.ShouldBeInRange(TimeSpan.FromSeconds(61), TimeSpan.FromMinutes(2));
        waits[5].ShouldBeNull();

        Task DeleteAsync() => limited.DeleteStepAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ChangeVersion_変更が終わるたびに増え_失敗しても増え_始めただけでは増えない()
    {
        var ct = TestContext.Current.CancellationToken;
        var before = service.ChangeVersion;
        var deleting = new TaskCompletionSource();
        steps.SoftDeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(deleting.Task);
        var change = service.DeleteStepAsync(Guid.NewGuid(), ct);
        service.ChangeVersion.ShouldBe(before);

        deleting.SetResult();
        await change;
        service.ChangeVersion.ShouldBe(before + 1);

        items.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((TaskItem?)null);
        await Should.ThrowAsync<KeyNotFoundException>(() => service.SetImportantAsync(Guid.NewGuid(), true, ct));
        service.ChangeVersion.ShouldBe(before + 2);
    }

    [Fact]
    public async Task WhenChangesFinished_順番を待つものも含めて_失敗しても_すべて終わるまで待つ()
    {
        var item = new TaskItem { Title = "牛乳" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        items.UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>()).Returns(first.Task, second.Task);
        service.HasPendingChanges.ShouldBeFalse();
        await service.WhenChangesFinishedAsync();

        var important = service.SetImportantAsync(item.Id, true, TestContext.Current.CancellationToken);
        var myDay = service.SetMyDayAsync(item.Id, true, TestContext.Current.CancellationToken);
        var finished = service.WhenChangesFinishedAsync();
        first.SetException(new IOException());
        await Should.ThrowAsync<IOException>(important);
        finished.IsCompleted.ShouldBeFalse();
        service.HasPendingChanges.ShouldBeTrue();

        second.SetResult();
        await finished;
        service.HasPendingChanges.ShouldBeFalse();
        await myDay;
    }

    [Fact]
    public async Task 変えない操作と同期の保存では_DataChangedを呼ばない()
    {
        var existing = new TaskList { Name = "Tasks", IsDefault = true, SortKey = "V" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([existing]);
        items.GetSmartListAsync(Arg.Any<SmartListKind>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        var count = 0;
        service.DataChanged += (_, _) => count++;

        await service.EnsureDefaultListAsync("タスク", TestContext.Current.CancellationToken);
        await service.RescheduleRemindersAsync(TestContext.Current.CancellationToken);
        await ((ILocalChangeGate)service).RunExclusiveAsync(() => Task.FromResult(0), TestContext.Current.CancellationToken);

        count.ShouldBe(0);
    }

    [Fact]
    public async Task 既定のリストを作ったときは_DataChangedを呼ぶ()
    {
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([]);
        var count = 0;
        service.DataChanged += (_, _) => count++;

        await service.EnsureDefaultListAsync("タスク", TestContext.Current.CancellationToken);

        count.ShouldBe(1);
    }

    [Fact]
    public async Task 同期の保存は_ほかの変更が終わるまで待つ()
    {
        var item = new TaskItem { Title = "牛乳" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        var release = new TaskCompletionSource();
        items.UpsertAsync(item, Arg.Any<CancellationToken>()).Returns(_ => release.Task);

        var saving = service.SetImportantAsync(item.Id, true, TestContext.Current.CancellationToken);
        var syncing = ((ILocalChangeGate)service).RunExclusiveAsync(() => Task.FromResult(1), TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        syncing.IsCompleted.ShouldBeFalse();

        release.SetResult();
        await saving;
        (await syncing).ShouldBe(1);
    }

    [Fact]
    public async Task DeleteList_既定のリストは削除できない()
    {
        var list = new TaskList { IsDefault = true };
        lists.GetAsync(list.Id, Arg.Any<CancellationToken>()).Returns(list);

        await Should.ThrowAsync<InvalidOperationException>(() => service.DeleteListAsync(list.Id, TestContext.Current.CancellationToken));
        await lists.DidNotReceive().SoftDeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddTask_リストの末尾に追加し_今日の予定にも入れられる()
    {
        var list = new TaskList { Name = "仕事" };
        var listId = list.Id;
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([new TaskList { Name = "タスク", IsDefault = true }, list]);
        items.GetByListAsync(listId, Arg.Any<CancellationToken>())
            .Returns([new TaskItem { ListId = listId, SortKey = "V" }, new TaskItem { ListId = listId, SortKey = "W" }]);

        var item = await service.AddTaskAsync(listId, "  牛乳を買う  ", addToMyDay: true, ct: TestContext.Current.CancellationToken);

        item.ListId.ShouldBe(listId);
        item.Title.ShouldBe("牛乳を買う");
        item.MyDayDate.ShouldBe(clock.Today);
        string.CompareOrdinal(item.SortKey, "W").ShouldBeGreaterThan(0);
        await items.Received(1).UpsertAsync(item, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddTask_リストが削除されていたら既定のリストの末尾に入れ_既定のリストも無ければ例外()
    {
        var defaultList = new TaskList { Name = "タスク", IsDefault = true };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([new TaskList { Name = "仕事" }, defaultList]);
        items.GetByListAsync(defaultList.Id, Arg.Any<CancellationToken>())
            .Returns([new TaskItem { ListId = defaultList.Id, SortKey = "W" }]);

        var item = await service.AddTaskAsync(Guid.NewGuid(), "牛乳", ct: TestContext.Current.CancellationToken);

        item.ListId.ShouldBe(defaultList.Id);
        string.CompareOrdinal(item.SortKey, "W").ShouldBeGreaterThan(0);

        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([]);
        await Should.ThrowAsync<KeyNotFoundException>(
            () => service.AddTaskAsync(Guid.NewGuid(), "牛乳", ct: TestContext.Current.CancellationToken));
        await items.Received(1).UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddTask_タイトルが空なら例外()
    {
        await Should.ThrowAsync<ArgumentException>(() => service.AddTaskAsync(Guid.NewGuid(), "   ", ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SetCompleted_完了日時を記録する()
    {
        var item = new TaskItem { Title = "A", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        var next = await service.SetCompletedAsync(item.Id, true, TestContext.Current.CancellationToken);

        next.ShouldBeNull();
        item.IsCompleted.ShouldBeTrue();
        item.CompletedAt.ShouldBe(clock.UtcNow);
        await reminders.Received(1).CancelAsync(item.Id);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)] // 繰り返しのタスクは、次の回を作るので残さない
    public async Task SetCompleted_その場に残すかを記録する(bool staysInPlace, bool recurring, bool expected)
    {
        var item = new TaskItem
        {
            Title = "A",
            SortKey = "V",
            DueDate = new DateOnly(2026, 12, 10),
            Recurrence = recurring ? new RecurrenceRule(RecurrenceFrequency.Daily) : null,
        };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.SetCompletedAsync(item.Id, true, staysInPlace, TestContext.Current.CancellationToken);

        item.IsCompleted.ShouldBeTrue();
        item.StaysInPlace.ShouldBe(expected);
    }

    [Fact]
    public async Task SetCompleted_未完了に戻すと_その場に残す印も外す()
    {
        var item = new TaskItem { Title = "A", SortKey = "V", IsCompleted = true, CompletedAt = clock.UtcNow, StaysInPlace = true };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.SetCompletedAsync(item.Id, false, staysInPlace: true, TestContext.Current.CancellationToken);

        item.IsCompleted.ShouldBeFalse();
        item.StaysInPlace.ShouldBeFalse();
    }

    [Fact]
    public async Task MoveStayingInPlaceTasks_その場に残しているタスクを_すべて完了済みに移す()
    {
        TaskItem[] staying =
        [
            new() { Title = "A", SortKey = "V", IsCompleted = true, StaysInPlace = true },
            new() { ListId = Guid.NewGuid(), Title = "B", SortKey = "V", IsCompleted = true, StaysInPlace = true },
        ];
        items.GetStayingInPlaceAsync(Arg.Any<CancellationToken>()).Returns(staying);
        var changed = 0;
        service.DataChanged += (_, _) => changed++;

        await service.MoveStayingInPlaceTasksAsync(TestContext.Current.CancellationToken);

        staying.ShouldAllBe(t => t.IsCompleted && !t.StaysInPlace);
        await items.Received(2).UpsertAsync(Arg.Is<TaskItem>(t => !t.StaysInPlace), Arg.Any<CancellationToken>());
        changed.ShouldBe(1); // 同期の「変えたとき」に使う
    }

    [Fact]
    public async Task SetCompleted_繰り返しなら次の回を作り_元のタスクは完了のまま残す()
    {
        var item = new TaskItem
        {
            Title = "ゴミ出し",
            SortKey = "V",
            IsImportant = true,
            DueDate = new DateOnly(2026, 12, 10),
            ReminderAt = new DateTimeOffset(2026, 12, 9, 23, 0, 0, TimeSpan.Zero),
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Weekly),
        };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        steps.GetByTaskAsync(item.Id, Arg.Any<CancellationToken>())
            .Returns([new TaskStep { TaskId = item.Id, Title = "分別する", IsCompleted = true, SortKey = "V" }]);

        var next = await service.SetCompletedAsync(item.Id, true, TestContext.Current.CancellationToken);

        item.IsCompleted.ShouldBeTrue();
        next.ShouldNotBeNull();
        next.Id.ShouldNotBe(item.Id);
        next.Title.ShouldBe("ゴミ出し");
        next.IsCompleted.ShouldBeFalse();
        next.IsImportant.ShouldBeTrue();
        next.DueDate.ShouldBe(new DateOnly(2026, 12, 17));
        next.ReminderAt.ShouldBe(new DateTimeOffset(2026, 12, 16, 23, 0, 0, TimeSpan.Zero));
        next.Recurrence.ShouldBe(item.Recurrence);

        // ステップは未完了に戻して引き継ぐ
        await items.Received(1).SaveWithNextOccurrenceAsync(
            item,
            next,
            Arg.Is<IReadOnlyList<TaskStep>>(l => l.Count == 1 && l[0].TaskId == next.Id && l[0].Title == "分別する" && !l[0].IsCompleted),
            Arg.Any<CancellationToken>());
        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());

        // 次の回のリマインダーを予約する
        await reminders.Received(1).ScheduleAsync(next);
    }

    [Fact]
    public async Task SetCompleted_繰り返しの次の回のIDは_完了したタスクのIDから決まる()
    {
        var item = new TaskItem
        {
            Title = "ゴミ出し",
            SortKey = "V",
            DueDate = new DateOnly(2026, 12, 10),
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Weekly),
        };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        var next = await service.SetCompletedAsync(item.Id, true, TestContext.Current.CancellationToken);

        next.ShouldNotBeNull();
        next.Id.ShouldBe(DeterministicId.ForNextOccurrence(item.Id));
    }

    [Fact]
    public async Task SetCompleted_次の回がもうあれば作らない()
    {
        var item = new TaskItem
        {
            Title = "ゴミ出し",
            SortKey = "V",
            DueDate = new DateOnly(2026, 12, 10),
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Weekly),
        };
        var existing = new TaskItem { Id = DeterministicId.ForNextOccurrence(item.Id), Title = "ゴミ出し" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        items.GetAsync(existing.Id, Arg.Any<CancellationToken>()).Returns(existing);

        var next = await service.SetCompletedAsync(item.Id, true, TestContext.Current.CancellationToken);

        next.ShouldBeNull();
        item.IsCompleted.ShouldBeTrue();
        await items.Received(1).UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
        await items.DidNotReceive().UpsertAsync(Arg.Is<TaskItem>(t => t.Id == existing.Id), Arg.Any<CancellationToken>());
        await steps.DidNotReceive().UpsertAsync(Arg.Any<TaskStep>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetCompleted_繰り返しの次の回は_完了したタスクがあった場所に入れる()
    {
        var listId = Guid.NewGuid();
        var before = new TaskItem { ListId = listId, Title = "前", SortKey = "M" };
        var item = new TaskItem
        {
            ListId = listId,
            Title = "ゴミ出し",
            SortKey = "V",
            DueDate = new DateOnly(2026, 12, 10),
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Weekly),
        };
        var after = new TaskItem { ListId = listId, Title = "後", SortKey = "W" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        items.GetByListAsync(listId, Arg.Any<CancellationToken>()).Returns([after, item, before]);

        var next = await service.SetCompletedAsync(item.Id, true, TestContext.Current.CancellationToken);

        next.ShouldNotBeNull();
        string.CompareOrdinal(next.SortKey, before.SortKey).ShouldBeGreaterThan(0);
        string.CompareOrdinal(next.SortKey, after.SortKey).ShouldBeLessThan(0);
    }

    [Fact]
    public async Task SetMyDay_今日の日付を入れる_外すとnull()
    {
        var item = new TaskItem { Title = "A", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.SetMyDayAsync(item.Id, true, TestContext.Current.CancellationToken);
        item.MyDayDate.ShouldBe(clock.Today);

        await service.SetMyDayAsync(item.Id, false, TestContext.Current.CancellationToken);
        item.MyDayDate.ShouldBeNull();
    }

    [Fact]
    public async Task RenameTask_前後の空白を除く_空なら例外()
    {
        var item = new TaskItem { Title = "A", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        var saved = await service.RenameTaskAsync(item.Id, "  牛乳を買う  ", TestContext.Current.CancellationToken);

        saved.Title.ShouldBe("牛乳を買う");
        await items.Received(1).UpsertAsync(item, Arg.Any<CancellationToken>());
        await Should.ThrowAsync<ArgumentException>(() => service.RenameTaskAsync(item.Id, "  ", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RenameTask_通知にタイトルを出すのでリマインダーを予約し直す()
    {
        var item = new TaskItem { Title = "A", SortKey = "V", ReminderAt = clock.UtcNow.AddHours(1) };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.RenameTaskAsync(item.Id, "B", TestContext.Current.CancellationToken);

        await reminders.Received(1).ScheduleAsync(item);
    }

    [Fact]
    public async Task RenameTask_同じタイトルなら保存しない()
    {
        var item = new TaskItem { Title = "A", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.RenameTaskAsync(item.Id, " A ", TestContext.Current.CancellationToken);

        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SnoozeReminder_今から10分後に予約し直す()
    {
        var item = new TaskItem { Title = "A", SortKey = "V", ReminderAt = clock.UtcNow.AddMinutes(-1) };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        var saved = await service.SnoozeReminderAsync(item.Id, TestContext.Current.CancellationToken);

        saved.ReminderAt.ShouldBe(clock.UtcNow.AddMinutes(10));
        await items.Received(1).UpsertAsync(item, Arg.Any<CancellationToken>());
        await reminders.Received(1).ScheduleAsync(item);
    }

    [Fact]
    public async Task RescheduleReminders_これから知らせる未完了のタスクだけを予約する()
    {
        var future = new TaskItem { Title = "未来", SortKey = "V", ReminderAt = clock.UtcNow.AddHours(1) };
        var past = new TaskItem { Title = "過去", SortKey = "W", ReminderAt = clock.UtcNow.AddHours(-1) };
        var none = new TaskItem { Title = "なし", SortKey = "X" };
        items.GetSmartListAsync(SmartListKind.All, clock.Today, Arg.Any<CancellationToken>()).Returns([future, past, none]);

        await service.RescheduleRemindersAsync(TestContext.Current.CancellationToken);

        await reminders.Received(1).RescheduleAllAsync(
            Arg.Is<IEnumerable<TaskItem>>(x => x.SequenceEqual(new[] { future })));
    }

    [Fact]
    public async Task SetNote_空白だけならメモなしにする()
    {
        var item = new TaskItem { Title = "A", SortKey = "V", Note = "前のメモ" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.SetNoteAsync(item.Id, "1 行目\n2 行目", TestContext.Current.CancellationToken);
        item.Note.ShouldBe("1 行目\n2 行目");

        await service.SetNoteAsync(item.Id, " \n ", TestContext.Current.CancellationToken);
        item.Note.ShouldBeNull();
    }

    [Fact]
    public async Task SetDueDate_期限を外すと繰り返しも外す()
    {
        var item = new TaskItem
        {
            Title = "A",
            SortKey = "V",
            DueDate = new DateOnly(2026, 12, 10),
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Daily),
        };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.SetDueDateAsync(item.Id, new DateOnly(2026, 12, 24), TestContext.Current.CancellationToken);
        item.DueDate.ShouldBe(new DateOnly(2026, 12, 24));
        item.Recurrence.ShouldNotBeNull();

        await service.SetDueDateAsync(item.Id, null, TestContext.Current.CancellationToken);
        item.DueDate.ShouldBeNull();
        item.Recurrence.ShouldBeNull();
    }

    [Fact]
    public async Task SetReminder_UTCで保存して予約し_外すと取り消す()
    {
        var item = new TaskItem { Title = "A", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        var at = new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.FromHours(9));

        await service.SetReminderAsync(item.Id, at, TestContext.Current.CancellationToken);

        item.ReminderAt.ShouldBe(at);
        item.ReminderAt!.Value.Offset.ShouldBe(TimeSpan.Zero);
        await reminders.Received(1).ScheduleAsync(item);

        await service.SetReminderAsync(item.Id, null, TestContext.Current.CancellationToken);

        item.ReminderAt.ShouldBeNull();
        await reminders.Received(1).CancelAsync(item.Id);
    }

    [Fact]
    public async Task SetReminder_過去の日時なら予約しない()
    {
        var item = new TaskItem { Title = "A", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.SetReminderAsync(item.Id, clock.UtcNow.AddMinutes(-1), TestContext.Current.CancellationToken);

        await reminders.DidNotReceive().ScheduleAsync(Arg.Any<TaskItem>());
        await reminders.Received(1).CancelAsync(item.Id);
    }

    [Fact]
    public async Task SetRecurrence_期限が無ければ今日を期限にする()
    {
        var item = new TaskItem { Title = "A", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.SetRecurrenceAsync(item.Id, new RecurrenceRule(RecurrenceFrequency.Weekly, 0), TestContext.Current.CancellationToken);

        item.DueDate.ShouldBe(clock.Today);
        item.Recurrence.ShouldBe(new RecurrenceRule(RecurrenceFrequency.Weekly, 1));
    }

    [Fact]
    public async Task SetRecurrence_外しても期限は残す()
    {
        var item = new TaskItem
        {
            Title = "A",
            SortKey = "V",
            DueDate = new DateOnly(2026, 12, 24),
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Monthly),
        };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.SetRecurrenceAsync(item.Id, null, TestContext.Current.CancellationToken);

        item.Recurrence.ShouldBeNull();
        item.DueDate.ShouldBe(new DateOnly(2026, 12, 24));
    }

    [Fact]
    public async Task RenameStep_前後の空白を除く()
    {
        var step = new TaskStep { Title = "A", SortKey = "V" };
        steps.GetAsync(step.Id, Arg.Any<CancellationToken>()).Returns(step);

        var saved = await service.RenameStepAsync(step.Id, "  分別する ", TestContext.Current.CancellationToken);

        saved.Title.ShouldBe("分別する");
        await steps.Received(1).UpsertAsync(step, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 変更の操作は同時に呼んでも1つずつ順に実行する()
    {
        var item = new TaskItem { Title = "A", SortKey = "V" };
        var firstUpsert = new TaskCompletionSource();
        var running = 0;
        var maxRunning = 0;
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            maxRunning = Math.Max(maxRunning, Interlocked.Increment(ref running));
            return item;
        });
        items.UpsertAsync(item, Arg.Any<CancellationToken>()).Returns(
            async _ =>
            {
                await firstUpsert.Task;
                Interlocked.Decrement(ref running);
            });

        var setNote = service.SetNoteAsync(item.Id, "メモ", TestContext.Current.CancellationToken);
        var setDue = service.SetDueDateAsync(item.Id, clock.Today, TestContext.Current.CancellationToken);
        firstUpsert.SetResult();
        await Task.WhenAll(setNote, setDue);

        maxRunning.ShouldBe(1);
        item.Note.ShouldBe("メモ");
        item.DueDate.ShouldBe(clock.Today);
    }

    [Fact]
    public async Task ReorderLists_動かしたリストのキーだけを変えて保存する()
    {
        var a = new TaskList { Name = "A", SortKey = "B" };
        var b = new TaskList { Name = "B", SortKey = "D" };
        var c = new TaskList { Name = "C", SortKey = "F" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([a, b, c]);

        // C を先頭へ
        var changed = await service.ReorderListsAsync(c.Id, [c.Id, a.Id, b.Id], TestContext.Current.CancellationToken);

        changed.ShouldBe([c]);
        string.CompareOrdinal(c.SortKey, a.SortKey).ShouldBeLessThan(0);
        a.SortKey.ShouldBe("B");
        b.SortKey.ShouldBe("D");
        await lists.Received(1).UpsertAsync(c, Arg.Any<CancellationToken>());
        await lists.Received(1).UpsertAsync(Arg.Any<TaskList>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReorderLists_キーが重複していたら_動かしたものと続くものを付け直す()
    {
        var a = new TaskList { Name = "A", SortKey = "V" };
        var b = new TaskList { Name = "B", SortKey = "V" };
        var c = new TaskList { Name = "C", SortKey = "V" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([a, b, c]);

        await service.ReorderListsAsync(c.Id, [a.Id, c.Id, b.Id], TestContext.Current.CancellationToken);

        new[] { a.SortKey, c.SortKey, b.SortKey }.ShouldBe(["V", "W", "X"]);
    }

    [Fact]
    public async Task ReorderLists_見つからないIDは無視する()
    {
        var a = new TaskList { Name = "A", SortKey = "B" };
        var b = new TaskList { Name = "B", SortKey = "D" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([a, b]);

        await service.ReorderListsAsync(b.Id, [b.Id, Guid.NewGuid(), a.Id], TestContext.Current.CancellationToken);

        string.CompareOrdinal(b.SortKey, a.SortKey).ShouldBeLessThan(0);
    }

    [Fact]
    public async Task ReorderLists_動かしたリストが無ければ例外()
    {
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([new TaskList { SortKey = "V" }]);

        await Should.ThrowAsync<KeyNotFoundException>(
            () => service.ReorderListsAsync(Guid.NewGuid(), [], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReorderTasks_同じリストのタスクの間に入れる()
    {
        var listId = Guid.NewGuid();
        var a = new TaskItem { ListId = listId, Title = "A", SortKey = "B" };
        var b = new TaskItem { ListId = listId, Title = "B", SortKey = "D" };
        var c = new TaskItem { ListId = listId, Title = "C", SortKey = "F" };
        items.GetAsync(a.Id, Arg.Any<CancellationToken>()).Returns(a);
        items.GetByListAsync(listId, Arg.Any<CancellationToken>()).Returns([a, b, c]);

        // A を B と C の間へ
        var changed = await service.ReorderTasksAsync(a.Id, [b.Id, a.Id, c.Id], TestContext.Current.CancellationToken);

        changed.ShouldBe([a]);
        string.CompareOrdinal(b.SortKey, a.SortKey).ShouldBeLessThan(0);
        string.CompareOrdinal(a.SortKey, c.SortKey).ShouldBeLessThan(0);
        await items.Received(1).UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReorderTasks_別のリストのタスクは並べる対象にしない()
    {
        var listId = Guid.NewGuid();
        var a = new TaskItem { ListId = listId, Title = "A", SortKey = "B" };
        var b = new TaskItem { ListId = listId, Title = "B", SortKey = "D" };
        var other = new TaskItem { ListId = Guid.NewGuid(), Title = "別", SortKey = "C" };
        items.GetAsync(b.Id, Arg.Any<CancellationToken>()).Returns(b);
        items.GetByListAsync(listId, Arg.Any<CancellationToken>()).Returns([a, b]);

        await service.ReorderTasksAsync(b.Id, [b.Id, other.Id, a.Id], TestContext.Current.CancellationToken);

        string.CompareOrdinal(b.SortKey, a.SortKey).ShouldBeLessThan(0);
        other.SortKey.ShouldBe("C");
    }

    [Theory]
    [InlineData("B,C,A", "B,C,A,T")] // いちばん下へ。画面では、追加したタスクはその下に出る
    [InlineData("C,A,B", "C,A,B,T")]
    [InlineData("B,A,C", "B,A,C,T")]
    [InlineData("A,T,B", "A,C,T,B")] // 画面に無い C は、後ろにあった T の前のまま
    [InlineData("C,T,A", "B,C,T,A")]
    public async Task ReorderTasks_画面にまだ無いタスクがあっても_キーが重ならず_その位置も変わらない(string shown, string expected)
    {
        var listId = Guid.NewGuid();
        List<TaskItem> all =
        [
            new() { ListId = listId, Title = "A", SortKey = "V" },
            new() { ListId = listId, Title = "B", SortKey = "W" },
            new() { ListId = listId, Title = "C", SortKey = "X" },
            new() { ListId = listId, Title = "T", SortKey = "Y" },
        ];
        var completed = new TaskItem { ListId = listId, Title = "完了", SortKey = "Y", IsCompleted = true };
        items.GetAsync(all[0].Id, Arg.Any<CancellationToken>()).Returns(all[0]);
        items.GetAsync(all[1].Id, Arg.Any<CancellationToken>()).Returns(all[1]);
        items.GetByListAsync(listId, Arg.Any<CancellationToken>()).Returns([.. all, completed]);
        var moved = expected == "A,C,T,B" ? all[1] : all[0];

        await service.ReorderTasksAsync(
            moved.Id, [.. shown.Split(',').Select(title => all.Single(t => t.Title == title).Id)], TestContext.Current.CancellationToken);

        string.Join(",", all.OrderBy(t => t.SortKey, StringComparer.Ordinal).Select(t => t.Title)).ShouldBe(expected);
        all.Select(t => t.SortKey).ShouldBeUnique();
        completed.SortKey.ShouldBe("Y"); // 完了済みの側にあるものは変えない
    }

    [Fact]
    public async Task ReorderLists_画面にまだ無いリストとキーが重ならない()
    {
        var a = new TaskList { Name = "A", SortKey = "V" };
        var b = new TaskList { Name = "B", SortKey = "W" };
        var added = new TaskList { Name = "追加", SortKey = "X" };
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([a, b, added]);

        await service.ReorderListsAsync(a.Id, [b.Id, a.Id], TestContext.Current.CancellationToken);

        new[] { a, b, added }.OrderBy(l => l.SortKey, StringComparer.Ordinal).ShouldBe([b, a, added]);
        a.SortKey.ShouldNotBe(added.SortKey);
    }

    [Fact]
    public async Task MoveTaskToList_移動先のリストの末尾に入れる()
    {
        var from = new TaskList { Name = "仕事", SortKey = "V" };
        var to = new TaskList { Name = "買い物", SortKey = "W" };
        var item = new TaskItem { ListId = from.Id, Title = "牛乳", SortKey = "V" };
        var existing = new TaskItem { ListId = to.Id, Title = "パン", SortKey = "M" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        lists.GetAsync(to.Id, Arg.Any<CancellationToken>()).Returns(to);
        items.GetByListAsync(to.Id, Arg.Any<CancellationToken>()).Returns([existing]);

        await service.MoveTaskToListAsync(item.Id, to.Id, TestContext.Current.CancellationToken);

        item.ListId.ShouldBe(to.Id);
        string.CompareOrdinal(item.SortKey, existing.SortKey).ShouldBeGreaterThan(0);
        await items.Received(1).UpsertAsync(item, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveTaskToList_同じリストなら何もしない()
    {
        var listId = Guid.NewGuid();
        var item = new TaskItem { ListId = listId, Title = "牛乳", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await service.MoveTaskToListAsync(item.Id, listId, TestContext.Current.CancellationToken);

        item.SortKey.ShouldBe("V");
        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveTaskToList_移動先のリストが無ければ例外()
    {
        var item = new TaskItem { ListId = Guid.NewGuid(), Title = "牛乳", SortKey = "V" };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        await Should.ThrowAsync<KeyNotFoundException>(
            () => service.MoveTaskToListAsync(item.Id, Guid.NewGuid(), TestContext.Current.CancellationToken));
        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteTasks_まとめて削除し_リマインダーも取り消す()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        await service.DeleteTasksAsync([a, b, a], TestContext.Current.CancellationToken);

        await items.Received(1).SoftDeleteAsync(a, Arg.Any<CancellationToken>());
        await items.Received(1).SoftDeleteAsync(b, Arg.Any<CancellationToken>());
        await reminders.Received(1).CancelAsync(a);
        await reminders.Received(1).CancelAsync(b);
    }

    [Fact]
    public async Task SetCompleted_次の回が日付の範囲を越えるなら_完了だけにする()
    {
        var item = new TaskItem
        {
            Title = "A",
            SortKey = "V",
            DueDate = DateOnly.MaxValue,
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Daily),
        };
        items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);

        var next = await service.SetCompletedAsync(item.Id, true, TestContext.Current.CancellationToken);

        next.ShouldBeNull();
        item.IsCompleted.ShouldBeTrue();
        await items.Received(1).UpsertAsync(item, Arg.Any<CancellationToken>());
    }
}
