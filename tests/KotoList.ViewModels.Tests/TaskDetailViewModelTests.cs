using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

public class TaskDetailViewModelTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    private readonly ITaskListRepository lists = Substitute.For<ITaskListRepository>();
    private readonly ITaskItemRepository items = Substitute.For<ITaskItemRepository>();
    private readonly ITaskStepRepository steps = Substitute.For<ITaskStepRepository>();
    private readonly IReminderScheduler reminders = Substitute.For<IReminderScheduler>();
    private readonly IClock clock = Substitute.For<IClock>();
    private readonly TaskList defaultList = new() { Name = "タスク", IsDefault = true, SortKey = "V" };
    private readonly TaskItem task;
    private readonly MainViewModel main;

    public TaskDetailViewModelTests()
    {
        clock.Today.Returns(Today);
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero));
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([defaultList]);
        items.GetSmartListAsync(Arg.Any<SmartListKind>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        steps.GetByTaskAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);

        task = new TaskItem { ListId = defaultList.Id, Title = "ゴミ出し", Note = "燃えるゴミ", SortKey = "V" };
        items.GetByListAsync(defaultList.Id, Arg.Any<CancellationToken>()).Returns(_ => [task]);

        // 保存したタスクを読み込むと、保存した内容が返るようにする（実際のリポジトリと同じく、別のインスタンスで返す）
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns(_ => Copy(task));
        items.When(x => x.UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>()))
            .Do(c => CopyTo(c.Arg<TaskItem>(), task));

        var taskService = new TaskService(lists, items, steps, reminders, clock);
        main = new MainViewModel(lists, items, steps, taskService, Substitute.For<IAppSettings>(), Substitute.For<ISoundEffects>(), clock, new ManualTimeProvider());
    }

    [Fact]
    public async Task タスクを選ぶと詳細ペインを作り_ステップを読み込む()
    {
        steps.GetByTaskAsync(task.Id, Arg.Any<CancellationToken>()).Returns(
        [
            new TaskStep { TaskId = task.Id, Title = "分別する", IsCompleted = true, SortKey = "V" },
            new TaskStep { TaskId = task.Id, Title = "出す", SortKey = "W" },
        ]);

        var detail = await SelectTaskAsync();

        detail.Title.ShouldBe("ゴミ出し");
        detail.Note.ShouldBe("燃えるゴミ");
        detail.Steps.Select(s => (s.Title, s.IsCompleted)).ShouldBe([("分別する", true), ("出す", false)]);
        main.IsDetailOpen.ShouldBeTrue();
    }

    [Fact]
    public async Task 選択を外すと詳細ペインを閉じる()
    {
        await SelectTaskAsync();

        main.SelectedTask = null;

        main.Detail.ShouldBeNull();
        main.IsDetailOpen.ShouldBeFalse();
    }

    [Fact]
    public async Task 一覧を読み込み直しても_同じタスクなら詳細ペインと編集中の内容はそのまま()
    {
        var detail = await SelectTaskAsync();
        detail.Note = "編集中";

        await main.ReloadTasksCommand.ExecuteAsync(null);

        main.Detail.ShouldBeSameAs(detail);
        detail.Item.ShouldBeSameAs(main.SelectedTask);
        detail.Note.ShouldBe("編集中");
    }

    [Fact]
    public async Task 重要を切り替えると_詳細ペインの表示も変わる()
    {
        var detail = await SelectTaskAsync();

        await main.ToggleImportantCommand.ExecuteAsync(main.SelectedTask);

        detail.IsImportant.ShouldBeTrue();
        main.SelectedTask!.IsImportant.ShouldBeTrue();
    }

    [Fact]
    public async Task SaveTitle_保存して一覧の項目にも反映する()
    {
        var detail = await SelectTaskAsync();
        var listItem = main.SelectedTask!;

        detail.Title = "  資源ゴミを出す ";
        await detail.SaveTitleCommand.ExecuteAsync(null);

        detail.Title.ShouldBe("資源ゴミを出す");
        listItem.Title.ShouldBe("資源ゴミを出す");
        task.Title.ShouldBe("資源ゴミを出す");
        detail.HasUnsavedChanges.ShouldBeFalse();
    }

    [Fact]
    public async Task SaveTitle_空にしたら元に戻して保存しない()
    {
        var detail = await SelectTaskAsync();

        detail.Title = "   ";
        await detail.SaveTitleCommand.ExecuteAsync(null);

        detail.Title.ShouldBe("ゴミ出し");
        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveNote_変わっていなければ保存しない()
    {
        var detail = await SelectTaskAsync();

        await detail.SaveNoteCommand.ExecuteAsync(null);
        await items.DidNotReceive().UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());

        detail.Note = "燃えないゴミ";
        await detail.SaveNoteCommand.ExecuteAsync(null);
        task.Note.ShouldBe("燃えないゴミ");
    }

    [Fact]
    public async Task 別のタスクに切り替えると_保存していないメモを保存する()
    {
        var other = new TaskItem { ListId = defaultList.Id, Title = "買い物", SortKey = "W" };
        items.GetByListAsync(defaultList.Id, Arg.Any<CancellationToken>()).Returns(_ => [task, other]);
        var detail = await SelectTaskAsync();
        detail.Note = "燃えないゴミ";

        main.SelectedTask = main.ActiveTasks.Single(t => t.Id == other.Id);

        task.Note.ShouldBe("燃えないゴミ");
        main.Detail!.TaskId.ShouldBe(other.Id);
    }

    [Fact]
    public async Task SetDueDate_一覧の項目の期限も変わる()
    {
        var detail = await SelectTaskAsync();

        await detail.SetDueDateCommand.ExecuteAsync(new DateOnly(2026, 12, 24));

        detail.DueDate.ShouldBe(new DateOnly(2026, 12, 24));
        main.SelectedTask!.DueDate.ShouldBe(new DateOnly(2026, 12, 24));
    }

    [Fact]
    public async Task SetRecurrence_期限が無ければ今日が期限になる()
    {
        var detail = await SelectTaskAsync();

        await detail.SetRecurrenceCommand.ExecuteAsync(new RecurrenceRule(RecurrenceFrequency.Weekly, 1, DaysOfWeek.Weekdays));

        detail.Recurrence.ShouldBe(new RecurrenceRule(RecurrenceFrequency.Weekly, 1, DaysOfWeek.Weekdays));
        detail.DueDate.ShouldBe(Today);

        await detail.SetDueDateCommand.ExecuteAsync(null);

        detail.DueDate.ShouldBeNull();
        detail.Recurrence.ShouldBeNull();
    }

    [Fact]
    public async Task SetReminder_予約する()
    {
        var detail = await SelectTaskAsync();
        var at = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

        await detail.SetReminderCommand.ExecuteAsync(at);

        detail.ReminderAt.ShouldBe(at);
        await reminders.Received(1).ScheduleAsync(Arg.Is<TaskItem>(t => t.Id == task.Id && t.ReminderAt == at));
    }

    [Fact]
    public async Task 削除済みのタスクを保存しようとしても例外にしない()
    {
        var detail = await SelectTaskAsync();
        items.GetAsync(task.Id, Arg.Any<CancellationToken>()).Returns((TaskItem?)null);

        detail.Note = "燃えないゴミ";
        await detail.SaveNoteCommand.ExecuteAsync(null);

        detail.HasUnsavedChanges.ShouldBeFalse();
    }

    [Fact]
    public async Task AddStep_末尾に追加して入力欄を空にする()
    {
        var detail = await SelectTaskAsync();
        detail.AddStepCommand.CanExecute(null).ShouldBeFalse();

        detail.NewStepTitle = " 分別する ";
        detail.AddStepCommand.CanExecute(null).ShouldBeTrue();
        await detail.AddStepCommand.ExecuteAsync(null);

        detail.NewStepTitle.ShouldBe("");
        detail.Steps.Select(s => s.Title).ShouldBe(["分別する"]);
        await steps.Received(1).UpsertAsync(
            Arg.Is<TaskStep>(s => s.TaskId == task.Id && s.Title == "分別する"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ステップの完了を切り替え_名前を変え_削除する()
    {
        var model = new TaskStep { TaskId = task.Id, Title = "分別する", SortKey = "V" };
        steps.GetByTaskAsync(task.Id, Arg.Any<CancellationToken>()).Returns([model]);
        steps.GetAsync(model.Id, Arg.Any<CancellationToken>()).Returns(model);
        var detail = await SelectTaskAsync();
        var step = detail.Steps.Single();

        await detail.ToggleStepCompletedCommand.ExecuteAsync(step);
        step.IsCompleted.ShouldBeTrue();
        model.IsCompleted.ShouldBeTrue();

        step.Title = " ";
        await detail.SaveStepTitleCommand.ExecuteAsync(step);
        step.Title.ShouldBe("分別する");

        step.Title = "缶とびんを分ける";
        await detail.SaveStepTitleCommand.ExecuteAsync(step);
        model.Title.ShouldBe("缶とびんを分ける");

        await detail.DeleteStepCommand.ExecuteAsync(step);
        detail.Steps.ShouldBeEmpty();
        await steps.Received(1).SoftDeleteAsync(model.Id, Arg.Any<CancellationToken>());
    }

    private async Task<TaskDetailViewModel> SelectTaskAsync()
    {
        await main.InitializeAsync("タスク");
        main.SelectedNavItem = main.Lists[0];
        await main.ReloadTasksCommand.ExecuteAsync(null);
        main.SelectedTask = main.ActiveTasks.Single(t => t.Id == task.Id);
        items.ClearReceivedCalls();
        return main.Detail.ShouldNotBeNull();
    }

    private static TaskItem Copy(TaskItem source)
    {
        var copy = new TaskItem { Id = source.Id };
        CopyTo(source, copy);
        return copy;
    }

    private static void CopyTo(TaskItem source, TaskItem target)
    {
        target.ListId = source.ListId;
        target.Title = source.Title;
        target.Note = source.Note;
        target.IsCompleted = source.IsCompleted;
        target.CompletedAt = source.CompletedAt;
        target.IsImportant = source.IsImportant;
        target.DueDate = source.DueDate;
        target.ReminderAt = source.ReminderAt;
        target.Recurrence = source.Recurrence;
        target.MyDayDate = source.MyDayDate;
        target.SortKey = source.SortKey;
    }

    [Fact]
    public async Task タイトルを空にして編集している間に受け取ったメモは_画面に出して上書きしない()
    {
        var detail = await SelectTaskAsync();
        detail.Title = "";
        task.Title = "受け取ったタイトル";
        task.Note = "受け取ったメモ";

        await main.ReloadAfterExternalChangeAsync();
        detail.Note.ShouldBe("受け取ったメモ");
        detail.Title.ShouldBe("");

        // 空のまま編集を終えると、受け取ったタイトルに戻る
        await detail.SaveChangesCommand.ExecuteAsync(null);
        detail.Title.ShouldBe("受け取ったタイトル");
        (task.Title, task.Note).ShouldBe(("受け取ったタイトル", "受け取ったメモ"));
    }

    [Fact]
    public async Task メモを編集している間に受け取ったタイトルは_画面に出し_メモは編集中のまま残す()
    {
        var detail = await SelectTaskAsync();
        detail.Note = "編集中";
        task.Title = "受け取ったタイトル";

        await main.ReloadAfterExternalChangeAsync();

        (detail.Title, detail.Note).ShouldBe(("受け取ったタイトル", "編集中"));
    }

    [Fact]
    public async Task 保存に失敗したら_入力を残し_次に保存できる()
    {
        var detail = await SelectTaskAsync();
        var fails = true;
        items.When(x => x.UpsertAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>()))
            .Do(_ =>
            {
                if (fails)
                {
                    throw new IOException();
                }
            });
        detail.Title = "新しいタイトル";
        detail.Note = "新しいメモ";

        await Should.ThrowAsync<IOException>(() => detail.SaveTitleCommand.ExecuteAsync(null));
        await Should.ThrowAsync<IOException>(() => detail.SaveNoteCommand.ExecuteAsync(null));
        detail.HasUnsavedChanges.ShouldBeTrue();

        fails = false;
        await detail.SaveChangesCommand.ExecuteAsync(null);
        detail.HasUnsavedChanges.ShouldBeFalse();
        (task.Title, task.Note).ShouldBe(("新しいタイトル", "新しいメモ"));
    }

    [Fact]
    public async Task AddStep_失敗したら_入力を戻す()
    {
        var detail = await SelectTaskAsync();
        steps.When(x => x.UpsertAsync(Arg.Any<TaskStep>(), Arg.Any<CancellationToken>())).Do(_ => throw new IOException());
        detail.NewStepTitle = "分別する";

        await Should.ThrowAsync<IOException>(() => detail.AddStepCommand.ExecuteAsync(null));

        detail.NewStepTitle.ShouldBe("分別する");
        detail.Steps.ShouldBeEmpty();
    }
}
