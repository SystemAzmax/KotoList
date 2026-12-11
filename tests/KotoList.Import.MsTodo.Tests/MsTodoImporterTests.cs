using KotoList.Core.Abstractions;
using KotoList.Core.Import;
using KotoList.Core.Models;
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
        source.GetTasksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([]);

        importer = new MsTodoImporter(source, store, lists, items, settings, NullLogger<MsTodoImporter>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Preview_リストごとの件数と_取り込み済みの件数を返す()
    {
        source.GetTasksAsync("L-default", Arg.Any<CancellationToken>()).Returns([TodoItem("a"), TodoItem("b", completed: true)]);
        source.GetTasksAsync("L-work", Arg.Any<CancellationToken>()).Returns([TodoItem("c")]);
        store.GetTasksBySourceAsync(TaskSources.MicrosoftToDo, Arg.Any<CancellationToken>())
            .Returns([new TaskItem { Title = "c", SourceId = "c", Source = TaskSources.MicrosoftToDo }]);

        var preview = await importer.PreviewAsync(Ct);

        preview.Lists.ShouldBe([
            new ImportListPreview("L-default", "Tasks", 2, 1, IsDefault: true),
            new ImportListPreview("L-work", "仕事", 1, 0, IsDefault: false),
        ]);
        preview.TotalTaskCount.ShouldBe(3);
        preview.AlreadyImportedTaskCount.ShouldBe(1);
    }

    [Fact]
    public async Task Import_既定のリストは既定のリストへ_ほかは新しいリストを作って取り込む()
    {
        source.GetTasksAsync("L-default", Arg.Any<CancellationToken>()).Returns([TodoItem("a")]);
        source.GetTasksAsync("L-work", Arg.Any<CancellationToken>()).Returns([
            TodoItem("old", created: new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), steps: ["手順1", "手順2"]),
            TodoItem("new", created: new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero)),
        ]);
        await importer.PreviewAsync(Ct);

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
        string.CompareOrdinal(work.SortKey, defaultList.SortKey).ShouldBeGreaterThan(0);

        // To Do と同じく、新しいものを上にする
        saved[1].Tasks.Select(t => t.Title).ShouldBe(["new", "old"]);
        saved[1].Tasks.ShouldAllBe(t => t.ListId == work.Id);
        string.CompareOrdinal(saved[1].Tasks[0].SortKey, saved[1].Tasks[1].SortKey).ShouldBeLessThan(0);
        saved[1].Steps.Select(s => s.Title).ShouldBe(["手順1", "手順2"]);
        saved[1].Steps.ShouldAllBe(s => s.TaskId == saved[1].Tasks[1].Id);

        // プレビューで読み込んだ内容を使い、もう一度読み込まない
        await source.Received(1).GetTasksAsync("L-work", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Import_選んだリストだけを_指定がなければ完了済みを除いて取り込む()
    {
        source.GetTasksAsync("L-work", Arg.Any<CancellationToken>()).Returns([TodoItem("open"), TodoItem("done", completed: true)]);

        var result = await importer.ImportAsync(new ImportOptions(["L-work"], IncludeCompleted: false), null, Ct);

        result.ImportedTaskCount.ShouldBe(1);
        saved.Single().Tasks.Single().Title.ShouldBe("open");
        await source.DidNotReceive().GetTasksAsync("L-default", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Import_前に取り込んだリストには_そのリストの末尾に取り込む()
    {
        var existingList = new TaskList { Name = "仕事（名前を変えた）", SortKey = "W", Source = TaskSources.MicrosoftToDo, SourceId = "L-work" };
        store.GetListsBySourceAsync(TaskSources.MicrosoftToDo, Arg.Any<CancellationToken>()).Returns([existingList]);
        items.GetByListAsync(existingList.Id, Arg.Any<CancellationToken>()).Returns([new TaskItem { ListId = existingList.Id, Title = "x", SortKey = "V" }]);
        source.GetTasksAsync("L-work", Arg.Any<CancellationToken>()).Returns([TodoItem("a")]);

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
        source.GetTasksAsync("L-work", Arg.Any<CancellationToken>()).Returns([TodoItem("a"), TodoItem("b")]);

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
        source.GetTasksAsync("L-work", Arg.Any<CancellationToken>()).Returns([TodoItem("a", important: true, steps: ["新しい手順"])]);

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
        source.GetTasksAsync("L-work", Arg.Any<CancellationToken>()).Returns([TodoItem("a"), TodoItem("b")]);
        var reports = new List<ImportProgress>();

        await importer.ImportAsync(new ImportOptions(["L-work"], true), new SyncProgress(reports.Add), Ct);

        reports.First().ShouldBe(new ImportProgress(0, 2, "仕事"));
        reports.Last().ShouldBe(new ImportProgress(2, 2, null));
    }

    [Fact]
    public async Task クライアントIDが無ければ_設定されていないことを知らせる()
    {
        settings.ClientId = "";

        var ex = await Should.ThrowAsync<ImportException>(() => importer.PreviewAsync(Ct));

        ex.Kind.ShouldBe(ImportErrorKind.NotConfigured);
        await source.DidNotReceive().GetListsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 通信の失敗は理由ごとに分ける()
    {
        source.GetListsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        (await Should.ThrowAsync<ImportException>(() => importer.PreviewAsync(Ct))).Kind.ShouldBe(ImportErrorKind.ConnectionFailed);

        source.GetListsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ODataError { ResponseStatusCode = 503 });
        (await Should.ThrowAsync<ImportException>(() => importer.PreviewAsync(Ct))).Kind.ShouldBe(ImportErrorKind.ServiceError);

        source.GetListsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(
            new Microsoft.Identity.Client.MsalClientException(Microsoft.Identity.Client.MsalError.AuthenticationCanceledError, "canceled"));
        (await Should.ThrowAsync<ImportException>(() => importer.PreviewAsync(Ct))).Kind.ShouldBe(ImportErrorKind.SignInCanceled);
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
    private sealed class SyncProgress(Action<ImportProgress> report) : IProgress<ImportProgress>
    {
        public void Report(ImportProgress value) => report(value);
    }
}
