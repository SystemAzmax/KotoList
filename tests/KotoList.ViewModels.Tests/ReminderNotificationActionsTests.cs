using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

public class ReminderNotificationActionsTests
{
    private readonly ITaskItemRepository items = Substitute.For<ITaskItemRepository>();
    private readonly IClock clock = Substitute.For<IClock>();
    private readonly TaskItem task = new() { Title = "報告書", SortKey = "V" };
    private readonly ReminderNotificationActions actions;

    public ReminderNotificationActionsTests()
    {
        clock.Today.Returns(new DateOnly(2026, 12, 10));
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero));
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(task);

        var taskService = new TaskService(
            Substitute.For<ITaskListRepository>(),
            items,
            Substitute.For<ITaskStepRepository>(),
            Substitute.For<IReminderScheduler>(),
            clock);
        actions = new ReminderNotificationActions(taskService);
    }

    [Fact]
    public async Task 完了にするを押したら_画面を出さずに完了にする()
    {
        var result = await actions.HandleAsync(Arguments("complete", task.Id.ToString("N")));

        result.ShouldBe(new ReminderNotificationResult(ShowWindow: false, task.Id));
        task.IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task 後で再通知を押したら_画面を出さずに10分後に変える()
    {
        var result = await actions.HandleAsync(Arguments("snooze", task.Id.ToString("N")));

        result.ShouldBe(new ReminderNotificationResult(ShowWindow: false, task.Id));
        task.ReminderAt.ShouldBe(clock.UtcNow.AddMinutes(10));
    }

    [Fact]
    public async Task 通知そのものを押したら_そのタスクを開く()
    {
        var result = await actions.HandleAsync(Arguments("open", task.Id.ToString("N")));

        result.ShouldBe(new ReminderNotificationResult(ShowWindow: true, task.Id));
        task.IsCompleted.ShouldBeFalse();
        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task タスクが削除されていたら_何もしない()
    {
        var result = await actions.HandleAsync(Arguments("complete", Guid.NewGuid().ToString("N")));

        result.ShouldBe(new ReminderNotificationResult(ShowWindow: false, TaskId: null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public async Task タスクのIDが読めなければ_画面だけ出す(string? taskId)
    {
        var result = await actions.HandleAsync(Arguments("complete", taskId));

        result.ShouldBe(new ReminderNotificationResult(ShowWindow: true, TaskId: null));
        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    private static Dictionary<string, string> Arguments(string action, string? taskId)
    {
        var arguments = new Dictionary<string, string> { ["action"] = action };
        if (taskId is not null)
        {
            arguments["taskId"] = taskId;
        }

        return arguments;
    }
}
