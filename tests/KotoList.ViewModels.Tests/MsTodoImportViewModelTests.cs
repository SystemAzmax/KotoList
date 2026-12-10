using KotoList.Core.Abstractions;
using KotoList.Core.Import;
using KotoList.Core.Models;
using KotoList.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace KotoList.ViewModels.Tests;

public class MsTodoImportViewModelTests
{
    private readonly ITaskImporter importer = Substitute.For<ITaskImporter>();
    private readonly ITaskItemRepository items = Substitute.For<ITaskItemRepository>();
    private readonly IReminderScheduler reminders = Substitute.For<IReminderScheduler>();
    private readonly MsTodoImportViewModel viewModel;

    private readonly ImportPreview preview = new(
        [
            new ImportListPreview("L1", "Tasks", TaskCount: 5, CompletedTaskCount: 2, IsDefault: true),
            new ImportListPreview("L2", "仕事", TaskCount: 3, CompletedTaskCount: 1),
        ],
        AlreadyImportedTaskCount: 2);

    public MsTodoImportViewModelTests()
    {
        var clock = Substitute.For<IClock>();
        items.GetSmartListAsync(Arg.Any<SmartListKind>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        var taskService = new TaskService(
            Substitute.For<ITaskListRepository>(), items, Substitute.For<ITaskStepRepository>(), reminders, clock);
        importer.PreviewAsync(Arg.Any<CancellationToken>()).Returns(preview);
        viewModel = new MsTodoImportViewModel(importer, taskService, NullLogger<MsTodoImportViewModel>.Instance);
    }

    [Fact]
    public async Task LoadPreview_リストをすべて選んだ状態で選ぶ段階にする()
    {
        await viewModel.LoadPreviewCommand.ExecuteAsync(null);

        viewModel.Stage.ShouldBe(ImportStage.Choosing);
        viewModel.Lists.Select(l => (l.Name, l.IsSelected)).ShouldBe([("Tasks", true), ("仕事", true)]);
        viewModel.AlreadyImportedCount.ShouldBe(2);
        viewModel.HasAlreadyImported.ShouldBeTrue();

        // 完了済みは最初は含めない
        viewModel.SelectedTaskCount.ShouldBe(5);
    }

    [Fact]
    public async Task 選ぶリストと完了済みの指定で_取り込む件数が変わる()
    {
        await viewModel.LoadPreviewCommand.ExecuteAsync(null);
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.Lists[0].IsSelected = false;
        viewModel.SelectedTaskCount.ShouldBe(2);
        changed.ShouldContain(nameof(MsTodoImportViewModel.SelectedTaskCount));

        viewModel.IncludeCompleted = true;
        viewModel.SelectedTaskCount.ShouldBe(3);

        viewModel.Lists[1].IsSelected = false;
        viewModel.ImportCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Import_選んだ内容で取り込み_リマインダーを予約し直す()
    {
        var result = new ImportResult(1, 4, 1, []);
        importer.ImportAsync(Arg.Any<ImportOptions>(), Arg.Any<IProgress<ImportProgress>>(), Arg.Any<CancellationToken>()).Returns(result);
        await viewModel.LoadPreviewCommand.ExecuteAsync(null);
        viewModel.Lists[0].IsSelected = false;
        viewModel.IncludeCompleted = true;
        viewModel.OverwriteDuplicates = true;

        await viewModel.ImportCommand.ExecuteAsync(null);

        viewModel.Stage.ShouldBe(ImportStage.Completed);
        viewModel.Result.ShouldBe(result);
        viewModel.HasImported.ShouldBeTrue();
        await importer.Received(1).ImportAsync(
            Arg.Is<ImportOptions>(o => o.ListSourceIds.SequenceEqual(new[] { "L2" }) && o.IncludeCompleted && o.OnDuplicate == DuplicateHandling.Overwrite),
            Arg.Any<IProgress<ImportProgress>>(),
            Arg.Any<CancellationToken>());
        await reminders.Received(1).RescheduleAllAsync(Arg.Any<IEnumerable<TaskItem>>());
    }

    [Fact]
    public async Task Import_中止したら中止の段階にして_それまでの分のリマインダーを予約する()
    {
        importer.ImportAsync(Arg.Any<ImportOptions>(), Arg.Any<IProgress<ImportProgress>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());
        await viewModel.LoadPreviewCommand.ExecuteAsync(null);

        await viewModel.ImportCommand.ExecuteAsync(null);

        viewModel.Stage.ShouldBe(ImportStage.Canceled);
        viewModel.HasImported.ShouldBeTrue();
        await reminders.Received(1).RescheduleAllAsync(Arg.Any<IEnumerable<TaskItem>>());
    }

    [Fact]
    public async Task LoadPreview_失敗したら理由を残し_もう一度試せる()
    {
        importer.PreviewAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ImportException(ImportErrorKind.SignInCanceled));

        await viewModel.LoadPreviewCommand.ExecuteAsync(null);

        viewModel.Stage.ShouldBe(ImportStage.Failed);
        viewModel.ErrorKind.ShouldBe(ImportErrorKind.SignInCanceled);
        viewModel.LoadPreviewCommand.CanExecute(null).ShouldBeTrue();
        viewModel.HasImported.ShouldBeFalse();

        importer.PreviewAsync(Arg.Any<CancellationToken>()).Returns(preview);
        await viewModel.LoadPreviewCommand.ExecuteAsync(null);

        viewModel.Stage.ShouldBe(ImportStage.Choosing);
        viewModel.ErrorKind.ShouldBeNull();
    }
}
