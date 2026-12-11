using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KotoList.Core.Import;
using KotoList.Core.Services;
using Microsoft.Extensions.Logging;

namespace KotoList.ViewModels;

/// <summary>To Do からの取り込みの段階（設計書 9.3）。</summary>
public enum ImportStage
{
    /// <summary>始める前（サインインして読み込む前）。</summary>
    Ready,

    /// <summary>サインインして、To Do のリストを読み込んでいる。</summary>
    Loading,

    /// <summary>取り込むリストを選んでいる。</summary>
    Choosing,

    /// <summary>取り込んでいる。</summary>
    Importing,

    /// <summary>取り込みが終わった。</summary>
    Completed,

    /// <summary>取り込みを途中で中止した。</summary>
    Canceled,

    /// <summary>失敗した。</summary>
    Failed,
}

/// <summary>
/// Microsoft To Do からの取り込みの画面（設計書 9.3）。
/// サインインしてプレビューを読み込み、取り込むリストと方法を選んで、取り込む。
/// </summary>
public sealed partial class MsTodoImportViewModel(
    ITaskImporter importer,
    TaskService taskService,
    ILogger<MsTodoImportViewModel> logger) : ObservableObject
{
    /// <summary>今の段階。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadPreviewCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial ImportStage Stage { get; private set; } = ImportStage.Ready;

    /// <summary>取り込めるリスト。</summary>
    public ObservableCollection<ImportListChoice> Lists { get; } = [];

    /// <summary>完了済みのタスクも取り込むか（完了済みは、取り込むときに読み込む）。</summary>
    [ObservableProperty]
    public partial bool IncludeCompleted { get; set; }

    /// <summary>前に取り込んだタスクを上書きするか（false ならスキップする）。</summary>
    [ObservableProperty]
    public partial bool OverwriteDuplicates { get; set; }

    /// <summary>ことリストにある、前に To Do から取り込んだタスクの数。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAlreadyImported))]
    public partial int AlreadyImportedCount { get; private set; }

    public bool HasAlreadyImported => AlreadyImportedCount > 0;

    /// <summary>選んだリストの未完了のタスクの数。</summary>
    public int SelectedTaskCount => Lists.Where(l => l.IsSelected).Sum(l => l.OpenTaskCount);

    /// <summary>読み込んだタスクの数（プレビューの読み込み中と、取り込む前に完了済みを読み込んでいるときの進み具合）。</summary>
    [ObservableProperty]
    public partial int LoadedCount { get; private set; }

    /// <summary>取り込む前に、完了済みのタスクを読み込んでいるか（全体の数はまだわからない）。</summary>
    [ObservableProperty]
    public partial bool IsLoadingBeforeImport { get; private set; }

    /// <summary>取り込んだタスクの数（進み具合）。</summary>
    [ObservableProperty]
    public partial int ProcessedCount { get; private set; }

    /// <summary>取り込むタスクの数（進み具合）。</summary>
    [ObservableProperty]
    public partial int TotalCount { get; private set; }

    /// <summary>
    /// 取り込んでいるリストの名前。無ければ空（画面の x:Bind の関数は、引数が null だと呼ばれないため null にしない）。
    /// </summary>
    [ObservableProperty]
    public partial string CurrentListName { get; private set; } = "";

    /// <summary>取り込みの結果。</summary>
    [ObservableProperty]
    public partial ImportResult? Result { get; private set; }

    /// <summary>失敗した理由。思いがけないエラーなら null。</summary>
    [ObservableProperty]
    public partial ImportErrorKind? ErrorKind { get; private set; }

    /// <summary>データを変えたか（途中で中止・失敗したときも含む）。true なら、画面のデータを読み込み直す。</summary>
    public bool HasImported { get; private set; }

    /// <summary>サインインして、To Do のリストを読み込む。</summary>
    [RelayCommand(CanExecute = nameof(CanLoadPreview), IncludeCancelCommand = true)]
    private async Task LoadPreviewAsync(CancellationToken ct)
    {
        Stage = ImportStage.Loading;
        ErrorKind = null;
        LoadedCount = 0;
        try
        {
            var preview = await importer.PreviewAsync(new Progress<int>(ShowLoadedCount), ct);

            foreach (var choice in Lists)
            {
                choice.PropertyChanged -= Choice_PropertyChanged;
            }

            Lists.Clear();
            foreach (var list in preview.Lists)
            {
                var choice = new ImportListChoice(list);
                choice.PropertyChanged += Choice_PropertyChanged;
                Lists.Add(choice);
            }

            AlreadyImportedCount = preview.AlreadyImportedTaskCount;
            OnPropertyChanged(nameof(SelectedTaskCount));
            Stage = ImportStage.Choosing;
        }
        catch (OperationCanceledException)
        {
            Stage = ImportStage.Ready;
        }
        catch (ImportException ex)
        {
            Fail(ex.Kind);
        }
        catch (Exception ex)
        {
            // 画面から呼ぶので投げ直さず、ログに残して「失敗」にする
            LogUnexpected(logger, ex);
            Fail(null);
        }
    }

    private bool CanLoadPreview() => Stage is ImportStage.Ready or ImportStage.Failed;

    /// <summary>選んだリストを取り込む。</summary>
    [RelayCommand(CanExecute = nameof(CanImport), IncludeCancelCommand = true)]
    private async Task ImportAsync(CancellationToken ct)
    {
        var options = new ImportOptions(
            Lists.Where(l => l.IsSelected).Select(l => l.SourceId).ToList(),
            IncludeCompleted,
            OverwriteDuplicates ? DuplicateHandling.Overwrite : DuplicateHandling.Skip);

        Stage = ImportStage.Importing;
        ProcessedCount = 0;
        TotalCount = SelectedTaskCount;
        LoadedCount = 0;
        IsLoadingBeforeImport = IncludeCompleted;
        HasImported = true;
        var progress = new Progress<ImportProgress>(p =>
        {
            if (p.LoadedTaskCount is { } loaded)
            {
                IsLoadingBeforeImport = true;
                ShowLoadedCount(loaded);
                return;
            }

            IsLoadingBeforeImport = false;
            ProcessedCount = p.ProcessedTaskCount;
            TotalCount = p.TotalTaskCount;
            CurrentListName = p.CurrentListName ?? "";
        });

        try
        {
            Result = await importer.ImportAsync(options, progress, ct);
            Stage = ImportStage.Completed;
        }
        catch (OperationCanceledException)
        {
            Stage = ImportStage.Canceled;
        }
        catch (ImportException ex)
        {
            Fail(ex.Kind);
        }
        catch (Exception ex)
        {
            // 画面から呼ぶので投げ直さず、ログに残して「失敗」にする
            LogUnexpected(logger, ex);
            Fail(null);
        }
        finally
        {
            IsLoadingBeforeImport = false;

            // 取り込んだタスクのリマインダーを予約する（途中で止まったときも、それまでの分を予約する）
            await taskService.RescheduleRemindersAsync(CancellationToken.None);
        }
    }

    /// <summary>リストを 1 つ以上選んでいれば取り込める（タスクの無いリストだけでも、リストは作る）。</summary>
    private bool CanImport() => Stage == ImportStage.Choosing && Lists.Any(l => l.IsSelected);

    private void Choice_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportListChoice.IsSelected))
        {
            OnPropertyChanged(nameof(SelectedTaskCount));
            ImportCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>読み込んだ数を表示する。並行して読んだ数の知らせは前後して届くことがあるので、減らさない。</summary>
    private void ShowLoadedCount(int count)
    {
        if (count > LoadedCount)
        {
            LoadedCount = count;
        }
    }

    private void Fail(ImportErrorKind? kind)
    {
        ErrorKind = kind;
        Stage = ImportStage.Failed;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "To Do からの取り込みで、思いがけないエラーが起きました")]
    private static partial void LogUnexpected(ILogger logger, Exception exception);
}

/// <summary>取り込むリストの選択肢。</summary>
public sealed partial class ImportListChoice(ImportListPreview preview) : ObservableObject
{
    public string SourceId => preview.SourceId;

    public string Name => preview.Name;

    /// <summary>未完了のタスクの数。</summary>
    public int OpenTaskCount => preview.OpenTaskCount;

    /// <summary>To Do の既定のリスト（「タスク」）か。ことリストの既定のリストに取り込む。</summary>
    public bool IsDefault => preview.IsDefault;

    /// <summary>取り込むか。最初はすべて選んでおく。</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;
}
