using KotoList.Core.Abstractions;
using KotoList.Core.Domain;
using KotoList.Core.Import;
using KotoList.Core.Models;
using KotoList.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Graph.Models;
using Microsoft.Graph.Models.ODataErrors;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using GraphTaskStatus = Microsoft.Graph.Models.TaskStatus;

namespace KotoList.Import.MsTodo.Tests;

public class MsTodoImporterTests
{
    private readonly IMsTodoSource source = Substitute.For<IMsTodoSource>();
    private readonly IImportRepository store = Substitute.For<IImportRepository>();
    private readonly ITaskListRepository lists = Substitute.For<ITaskListRepository>();
    private readonly ITaskItemRepository items = Substitute.For<ITaskItemRepository>();
    private readonly MsTodoImportSettings settings = new() { ClientId = "client-id", TimeZone = TimeZoneInfo.Utc };
    private readonly List<ImportBatch> saved = [];
    private readonly TaskList defaultList = new() { Name = "タスク", IsDefault = true, SortKey = "V" };
    private readonly MsTodoImporter importer;

    private readonly TodoTaskList todoDefault = new() { Id = "L-default", DisplayName = "Tasks", WellknownListName = WellknownListName.DefaultList };
    private readonly TodoTaskList todoWork = new() { Id = "L-work", DisplayName = "仕事", WellknownListName = WellknownListName.None };

    public MsTodoImporterTests()
    {
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([defaultList]);
        items.GetByListAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        store.GetListsBySourceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([]);
        store.GetTasksBySourceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([]);
        store.SaveAsync(Arg.Do<ImportBatch>(saved.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        source.GetListsAsync(Arg.Any<CancellationToken>()).Returns([todoDefault, todoWork]);
        source.GetTasksAsync(Arg.Any<string>(), Arg.Any<MsTodoTaskFilter>(), Arg.Any<IProgress<int>?>(), Arg.Any<CancellationToken>()).Returns([]);

        var gate = new TaskService(
            lists, items, Substitute.For<ITaskStepRepository>(), Substitute.For<IReminderScheduler>(), Substitute.For<IClock>());
        importer = new MsTodoImporter(source, store, lists, items, gate, settings, NullLogger<MsTodoImporter>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IProgress<int>? AnyProgress => Arg.Any<IProgress<int>?>();

    /// <summary>To Do のリストの未完了のタスク。読んだ件数として、タスクの数を知らせる。</summary>
    private void OpenTasks(string listId, IReadOnlyList<TodoTask> tasks) => SetTasks(listId, MsTodoTaskFilter.Open, tasks);

    /// <summary>To Do のリストの完了済みのタスク。読んだ件数として、タスクの数を知らせる。</summary>
    private void CompletedTasks(string listId, IReadOnlyList<TodoTask> tasks) => SetTasks(listId, MsTodoTaskFilter.Completed, tasks);

    private void SetTasks(string listId, MsTodoTaskFilter filter, IReadOnlyList<TodoTask> tasks) =>
        source.GetTasksAsync(listId, filter, Arg.Any<IProgress<int>?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                call.ArgAt<IProgress<int>?>(2)?.Report(tasks.Count);
                return tasks;
            });

    [Fact]
    public async Task Preview_リストごとの件数と_取り込み済みの件数を返す()
    {
        OpenTasks("L-default", [TodoItem("a"), TodoItem("b")]);
        OpenTasks("L-work", [TodoItem("c")]);
        store.GetTasksBySourceAsync(TaskSources.MicrosoftToDo, Arg.Any<CancellationToken>())
            .Returns([new TaskItem { Title = "x", SourceId = "x", Source = TaskSources.MicrosoftToDo }]);
        var loaded = new List<int>();

        var preview = await importer.PreviewAsync(new SyncProgress<int>(loaded.Add), Ct);

        preview.Lists.ShouldBe([
            new ImportListPreview("L-default", "Tasks", 2, IsDefault: true),
            new ImportListPreview("L-work", "仕事", 1, IsDefault: false),
        ]);
        preview.TotalOpenTaskCount.ShouldBe(3);

        // 前に取り込んだタスクは、ことリストの側で数える（完了済みは読んでいないため）
        preview.AlreadyImportedTaskCount.ShouldBe(1);

        // 読み込んだ件数の合計を知らせる
        loaded.Max().ShouldBe(3);

        // 完了済みは、取り込むときまで読まない
        await source.DidNotReceive().GetTasksAsync(Arg.Any<string>(), MsTodoTaskFilter.Completed, AnyProgress, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Preview_リストは並行して読み_並びはTo_Doのままにする()
    {
        // 先頭のリストの読み込みが後から終わる
        var slow = new TaskCompletionSource<IReadOnlyList<TodoTask>>();
        source.GetTasksAsync("L-default", MsTodoTaskFilter.Open, AnyProgress, Arg.Any<CancellationToken>()).Returns(slow.Task);
        OpenTasks("L-work", [TodoItem("c")]);

        var previewTask = importer.PreviewAsync(null, Ct);
        // 先頭のリストを待たずに、次のリストを読み始めている
        _ = source.Received().GetTasksAsync("L-work", MsTodoTaskFilter.Open, AnyProgress, Arg.Any<CancellationToken>());
        slow.SetResult([TodoItem("a")]);
        var preview = await previewTask;

        preview.Lists.Select(l => l.SourceId).ShouldBe(["L-default", "L-work"]);
    }

    [Fact]
    public async Task Import_既定のリストは既定のリストへ_ほかは新しいリストを作って取り込む()
    {
        OpenTasks("L-default", [TodoItem("a")]);
        OpenTasks("L-work", [
            TodoItem("old", created: new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), steps: ["手順1", "手順2"]),
            TodoItem("new", created: new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero)),
        ]);
        await importer.PreviewAsync(null, Ct);

        var result = await importer.ImportAsync(new ImportOptions(["L-default", "L-work"], IncludeCompleted: false), null, Ct);

        result.ImportedListCount.ShouldBe(1);
        result.ImportedTaskCount.ShouldBe(3);
        result.SkippedTaskCount.ShouldBe(0);
        saved.Count.ShouldBe(2);

        saved[0].Lists.ShouldBeEmpty();
        saved[0].Tasks.Single().ListId.ShouldBe(defaultList.Id);

        var work = saved[1].Lists.Single();
        work.Name.ShouldBe("仕事");
        work.Source.ShouldBe(TaskSources.MicrosoftToDo);
        work.SourceId.ShouldBe("L-work");
        work.Id.ShouldBe(DeterministicId.ForImportedList(TaskSources.MicrosoftToDo, "L-work"));
        string.CompareOrdinal(work.SortKey, defaultList.SortKey).ShouldBeGreaterThan(0);

        // To Do と同じく、新しいものを上にする
        saved[1].Tasks.Select(t => t.Title).ShouldBe(["new", "old"]);
        saved[1].Tasks.ShouldAllBe(t => t.ListId == work.Id);
        string.CompareOrdinal(saved[1].Tasks[0].SortKey, saved[1].Tasks[1].SortKey).ShouldBeLessThan(0);
        saved[1].Steps.Select(s => s.Title).ShouldBe(["手順1", "手順2"]);
        saved[1].Steps.ShouldAllBe(s => s.TaskId == saved[1].Tasks[1].Id);

        // プレビューで読み込んだ内容を使い、もう一度読み込まない
        await source.Received(1).GetTasksAsync("L-work", MsTodoTaskFilter.Open, AnyProgress, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Import_選んだリストだけを_指定がなければ完了済みを読まずに取り込む()
    {
        OpenTasks("L-work", [TodoItem("open")]);
        CompletedTasks("L-work", [TodoItem("done", completed: true)]);

        var result = await importer.ImportAsync(new ImportOptions(["L-work"], IncludeCompleted: false), null, Ct);

        result.ImportedTaskCount.ShouldBe(1);
        saved.Single().Tasks.Single().Title.ShouldBe("open");
        await source.DidNotReceive().GetTasksAsync("L-default", Arg.Any<MsTodoTaskFilter>(), AnyProgress, Arg.Any<CancellationToken>());
        await source.DidNotReceive().GetTasksAsync(Arg.Any<string>(), MsTodoTaskFilter.Completed, AnyProgress, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Import_完了済みも含めるときは_取り込むときに読み込み_読み込んだ件数を知らせる()
    {
        OpenTasks("L-work", [TodoItem("open", created: new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero))]);
        CompletedTasks("L-work", [
            TodoItem("done1", completed: true, created: new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)),
            TodoItem("done2", completed: true, created: new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero)),
        ]);
        await importer.PreviewAsync(null, Ct);
        var reports = new List<ImportProgress>();

        var result = await importer.ImportAsync(new ImportOptions(["L-work"], IncludeCompleted: true), new SyncProgress<ImportProgress>(reports.Add), Ct);

        result.ImportedTaskCount.ShouldBe(3);
        saved.Single().Tasks.Select(t => t.Title).ShouldBe(["done2", "open", "done1"]);

        // 完了済みを読み込んでいる間は、読み込んだ数を知らせ、そのあと取り込みの進み具合を知らせる
        reports[0].ShouldBe(new ImportProgress(0, 0, null, LoadedTaskCount: 2));
        reports[1].ShouldBe(new ImportProgress(0, 3, "仕事"));

        // 未完了はプレビューで読んだものを使う
        await source.Received(1).GetTasksAsync("L-work", MsTodoTaskFilter.Open, AnyProgress, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Import_前に取り込んだリストには_そのリストの末尾に取り込む()
    {
        var existingList = new TaskList { Name = "仕事（名前を変えた）", SortKey = "W", Source = TaskSources.MicrosoftToDo, SourceId = "L-work" };
        store.GetListsBySourceAsync(TaskSources.MicrosoftToDo, Arg.Any<CancellationToken>()).Returns([existingList]);
        items.GetByListAsync(existingList.Id, Arg.Any<CancellationToken>()).Returns([new TaskItem { ListId = existingList.Id, Title = "x", SortKey = "V" }]);
        OpenTasks("L-work", [TodoItem("a")]);

        var result = await importer.ImportAsync(new ImportOptions(["L-work"], IncludeCompleted: true), null, Ct);

        result.ImportedListCount.ShouldBe(0);
        saved.Single().Lists.ShouldBeEmpty();
        saved.Single().Tasks.Single().ListId.ShouldBe(existingList.Id);
        string.CompareOrdinal(saved.Single().Tasks.Single().SortKey, "V").ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Import_取り込み済みのタスクは_スキップを選んだら取り込まない()
    {
        store.GetTasksBySourceAsync(TaskSources.MicrosoftToDo, Arg.Any<CancellationToken>())
            .Returns([new TaskItem { Title = "a", SourceId = "a", Source = TaskSources.MicrosoftToDo }]);
        OpenTasks("L-work", [TodoItem("a"), TodoItem("b")]);

        var result = await importer.ImportAsync(new ImportOptions(["L-work"], true, DuplicateHandling.Skip), null, Ct);

        result.ImportedTaskCount.ShouldBe(1);
        result.SkippedTaskCount.ShouldBe(1);
        saved.Single().Tasks.Single().Title.ShouldBe("b");
    }

    [Fact]
    public async Task Import_取り込み済みのタスクは_上書きを選んだら内容だけを変える()
    {
        var movedList = Guid.NewGuid();
        var existing = new TaskItem
        {
            ListId = movedList,
            Title = "古いタイトル",
            SortKey = "X",
            MyDayDate = new DateOnly(2026, 12, 10),
            Source = TaskSources.MicrosoftToDo,
            SourceId = "a",
        };
        store.GetTasksBySourceAsync(TaskSources.MicrosoftToDo, Arg.Any<CancellationToken>()).Returns([existing]);
        OpenTasks("L-work", [TodoItem("a", important: true, steps: ["新しい手順"])]);

        var result = await importer.ImportAsync(new ImportOptions(["L-work"], true, DuplicateHandling.Overwrite), null, Ct);

        result.ImportedTaskCount.ShouldBe(1);
        var task = saved.Single().Tasks.Single();
        task.Id.ShouldBe(existing.Id);
        task.Title.ShouldBe("a");
        task.IsImportant.ShouldBeTrue();

        // ことリストで変えたリスト、並び順、「今日の予定」はそのまま
        task.ListId.ShouldBe(movedList);
        task.SortKey.ShouldBe("X");
        task.MyDayDate.ShouldBe(new DateOnly(2026, 12, 10));

        saved.Single().ReplaceStepsOfTaskIds.ShouldBe([existing.Id]);
        saved.Single().Steps.Single().TaskId.ShouldBe(existing.Id);
    }

    [Fact]
    public async Task Import_進み具合を知らせる()
    {
        OpenTasks("L-work", [TodoItem("a"), TodoItem("b")]);
        var reports = new List<ImportProgress>();

        await importer.ImportAsync(new ImportOptions(["L-work"], false), new SyncProgress<ImportProgress>(reports.Add), Ct);

        // プレビューをしていないので、まず未完了のタスクを読み込む
        reports[0].ShouldBe(new ImportProgress(0, 0, null, LoadedTaskCount: 2));
        reports[1].ShouldBe(new ImportProgress(0, 2, "仕事"));
        reports[^1].ShouldBe(new ImportProgress(2, 2, null));
    }

    [Fact]
    public async Task クライアントIDが無ければ_設定されていないことを知らせる()
    {
        settings.ClientId = "";

        var ex = await Should.ThrowAsync<ImportException>(() => importer.PreviewAsync(null, Ct));

        ex.Kind.ShouldBe(ImportErrorKind.NotConfigured);
        await source.DidNotReceive().GetListsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 通信の失敗は理由ごとに分ける()
    {
        source.GetListsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        (await Should.ThrowAsync<ImportException>(() => importer.PreviewAsync(null, Ct))).Kind.ShouldBe(ImportErrorKind.ConnectionFailed);

        source.GetListsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ODataError { ResponseStatusCode = 503 });
        (await Should.ThrowAsync<ImportException>(() => importer.PreviewAsync(null, Ct))).Kind.ShouldBe(ImportErrorKind.ServiceError);

        source.GetListsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(
            new Microsoft.Identity.Client.MsalClientException(Microsoft.Identity.Client.MsalError.AuthenticationCanceledError, "canceled"));
        (await Should.ThrowAsync<ImportException>(() => importer.PreviewAsync(null, Ct))).Kind.ShouldBe(ImportErrorKind.SignInCanceled);
    }

    [Fact]
    public void ログに残すエラーコードはアカウントの情報を含まない()
    {
        var service = new Microsoft.Identity.Client.MsalServiceException(
            "unauthorized_client",
            "AADSTS700016: Application with identifier 'x' was not found in the directory 'user@example.com'.");
        MsTodoImporter.DescribeErrorCode(service).ShouldBe("unauthorized_client, AADSTS700016");

        MsTodoImporter.DescribeErrorCode(new ODataError { ResponseStatusCode = 503 }).ShouldBe("HTTP 503");
        MsTodoImporter.DescribeErrorCode(new HttpRequestException("user@example.com")).ShouldBe("-");
    }

    private static TodoTask TodoItem(
        string id,
        bool completed = false,
        bool important = false,
        DateTimeOffset? created = null,
        string[]? steps = null) => new()
        {
            Id = id,
            Title = id,
            Status = completed ? GraphTaskStatus.Completed : GraphTaskStatus.NotStarted,
            Importance = important ? Importance.High : Importance.Normal,
            CreatedDateTime = created,
            ChecklistItems = steps?.Select(s => new ChecklistItem { DisplayName = s }).ToList(),
        };

    /// <summary>報告をすぐに受け取る <see cref="IProgress{T}"/>（<see cref="Progress{T}"/> は別のスレッドで受け取るため）。</summary>
    private sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
