using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;

namespace KotoList.ViewModels;

/// <summary>
/// 詳細ペイン（タイトル、ステップ、期限、リマインダー、繰り返し、メモ。設計書 8 章）。
/// </summary>
/// <remarks>
/// 完了、重要、「今日の予定」の切り替えは一覧の並びも変わるので、<see cref="MainViewModel"/> のコマンドで行う。
/// それ以外の変更は一覧を読み込み直さず、一覧の項目（<see cref="Item"/>）だけを更新する。
/// </remarks>
public sealed partial class TaskDetailViewModel : ObservableObject
{
    private readonly TaskService taskService;
    private readonly ITaskStepRepository steps;
    private readonly IClock clock;
    private string savedTitle;
    private string savedNote;

    /// <summary>タイトル、メモ、ステップのタイトルを保存している途中の数。</summary>
    private int savingCount;

    public TaskDetailViewModel(TaskItemViewModel item, TaskService taskService, ITaskStepRepository steps, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(taskService);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(clock);

        this.taskService = taskService;
        this.steps = steps;
        this.clock = clock;
        Item = item;
        Title = savedTitle = item.Model.Title;
        Note = savedNote = item.Model.Note ?? "";
        Refresh(item.Model);
    }

    /// <summary>一覧の項目。</summary>
    public TaskItemViewModel Item { get; private set; }

    public Guid TaskId => Item.Id;

    /// <summary>ステップ。<see cref="LoadStepsCommand"/> で読み込む。</summary>
    public ObservableCollection<TaskStepViewModel> Steps { get; } = [];

    /// <summary>タイトル（編集中の値）。<see cref="SaveTitleCommand"/> で保存する。</summary>
    [ObservableProperty]
    public partial string Title { get; set; }

    /// <summary>メモ（編集中の値）。メモが無ければ空。<see cref="SaveNoteCommand"/> で保存する。</summary>
    [ObservableProperty]
    public partial string Note { get; set; }

    [ObservableProperty]
    public partial bool IsCompleted { get; private set; }

    [ObservableProperty]
    public partial bool IsImportant { get; private set; }

    [ObservableProperty]
    public partial bool IsInMyDay { get; private set; }

    [ObservableProperty]
    public partial DateOnly? DueDate { get; private set; }

    /// <summary>リマインダーの日時（UTC）。</summary>
    [ObservableProperty]
    public partial DateTimeOffset? ReminderAt { get; private set; }

    [ObservableProperty]
    public partial RecurrenceRule? Recurrence { get; private set; }

    /// <summary>ステップの追加欄の入力。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddStepCommand))]
    public partial string NewStepTitle { get; set; } = "";

    /// <summary>タイトルかメモに、保存していない変更があるか。</summary>
    public bool HasUnsavedChanges => Title.Trim() != savedTitle || Note != savedNote;

    /// <summary>
    /// 入力した文字（ステップのタイトルも）が、まだ保存されていないか。保存している途中も含む（失敗するかもしれないため）。
    /// </summary>
    internal bool HasUnsavedInput =>
        savingCount > 0 || HasUnsavedChanges || Steps.Any(s => s.Title.Trim() != s.SavedTitle);

    /// <summary>
    /// 一覧を読み込み直して、同じタスクの項目が新しくなったときに呼ぶ。
    /// 編集中のタイトルとメモはそのままにして、それ以外の表示を更新する。
    /// </summary>
    internal void Attach(TaskItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Id != TaskId)
        {
            throw new ArgumentException("別のタスクの項目です。", nameof(item));
        }

        Item = item;
        Refresh(item.Model);

        // 完了の切り替えに失敗したときは、値が同じままでもチェックの表示だけが変わっているので、いつも知らせて元に戻す
        OnPropertyChanged(nameof(IsCompleted));
    }

    /// <summary>
    /// 同期でほかの端末の変更を受け取ったあとに呼ぶ。タイトルとメモのうち、編集・保存していないほうを、
    /// 受け取った内容にする（編集中のほうは、編集中の内容を残す。同期の形式 3.10）。
    /// </summary>
    internal void AcceptReceivedText()
    {
        if (SaveChangesCommand.IsRunning)
        {
            return;
        }

        if (!SaveTitleCommand.IsRunning)
        {
            if (Title.Trim() == savedTitle)
            {
                Title = savedTitle = Item.Model.Title;
            }
            else if (string.IsNullOrWhiteSpace(Title))
            {
                // 空のまま編集を終えたら、受け取ったタイトルに戻す
                savedTitle = Item.Model.Title;
            }
        }

        if (!SaveNoteCommand.IsRunning && Note == savedNote)
        {
            Note = savedNote = Item.Model.Note ?? "";
        }
    }

    /// <summary>
    /// 同期の前に、編集中のタイトルとメモを保存する。入力の途中でも呼ばれるので、表示している文字は変えない
    /// （前後の空白を取った値や元のタイトルを入れると、入力中の文字やカーソルが動くため）。空のタイトルは保存しない。
    /// </summary>
    internal async Task SaveTextForSyncAsync()
    {
        var title = Title.Trim();
        if (title.Length > 0 && title != savedTitle)
        {
            await ApplyTitleAsync(title);
        }

        var note = Note;
        if (note != savedNote)
        {
            await ApplyNoteAsync(note);
        }
    }

    /// <summary>
    /// 同期で受け取ったステップを反映する。項目は作り直さずに ID で合わせ、編集中のステップのタイトルは残す
    /// （作り直すと、入力中の欄が消えてフォーカスが外れるため。同期の形式 3.10）。
    /// </summary>
    internal async Task ReloadStepsAfterSyncAsync()
    {
        var loaded = await steps.GetByTaskAsync(TaskId);
        var loadedIds = loaded.Select(s => s.Id).ToHashSet();
        foreach (var removed in Steps.Where(s => !loadedIds.Contains(s.Id)).ToList())
        {
            Steps.Remove(removed);
        }

        for (var i = 0; i < loaded.Count; i++)
        {
            var step = loaded[i];
            var index = IndexOfStep(step.Id);
            if (index < 0)
            {
                Steps.Insert(i, new TaskStepViewModel(step));
                continue;
            }

            var shown = Steps[index];
            if (shown.Title == shown.SavedTitle)
            {
                shown.Title = step.Title;
            }

            shown.SavedTitle = step.Title;
            shown.IsCompleted = step.IsCompleted;
            if (index != i)
            {
                Steps.Move(index, i);
            }
        }
    }

    /// <summary>ステップを読み込み直す。編集中のステップのタイトルは残す（保存できなかった入力を、もう一度出すとき）。</summary>
    [RelayCommand]
    private Task ReloadStepsKeepingInputAsync() => ReloadStepsAfterSyncAsync();

    private int IndexOfStep(Guid stepId)
    {
        for (var i = 0; i < Steps.Count; i++)
        {
            if (Steps[i].Id == stepId)
            {
                return i;
            }
        }

        return -1;
    }

    [RelayCommand]
    private async Task LoadStepsAsync()
    {
        var loaded = await steps.GetByTaskAsync(TaskId);
        Steps.Clear();
        foreach (var step in loaded)
        {
            Steps.Add(new TaskStepViewModel(step));
        }
    }

    /// <summary>編集中のタイトルを保存する。空にしたときは元に戻す。</summary>
    [RelayCommand]
    private async Task SaveTitleAsync()
    {
        var title = Title.Trim();
        if (title.Length == 0)
        {
            Title = savedTitle;
            return;
        }

        Title = title;
        if (title == savedTitle)
        {
            return;
        }

        await ApplyTitleAsync(title);
    }

    /// <summary>編集中のメモを保存する。</summary>
    [RelayCommand]
    private async Task SaveNoteAsync()
    {
        var note = Note;
        if (note == savedNote)
        {
            return;
        }

        await ApplyNoteAsync(note);
    }

    /// <summary>編集中のタイトルとメモを保存する（別のタスクに切り替えるときなど）。</summary>
    [RelayCommand]
    private async Task SaveChangesAsync()
    {
        await SaveTitleAsync();
        await SaveNoteAsync();
    }

    /// <summary>
    /// 閉じたあとに残っている入力（ステップのタイトルも）を保存する。保存している途中なら、終わるのを待ち、失敗していたらもう一度保存する。
    /// </summary>
    internal async Task SaveRemainingInputAsync()
    {
        foreach (var command in new[] { SaveChangesCommand, SaveTitleCommand, SaveNoteCommand })
        {
            if (command.ExecutionTask is { IsCompleted: false } saving)
            {
                // 失敗は、下でもう一度保存して確かめる
                await saving.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        await SaveChangesAsync();
        foreach (var step in Steps.ToList())
        {
            await SaveStepTitleAsync(step);
        }
    }

    /// <summary>期限を変える。null なら期限を外す（繰り返しも外れる）。</summary>
    [RelayCommand]
    private Task SetDueDateAsync(DateOnly? dueDate) =>
        ApplyAsync(id => taskService.SetDueDateAsync(id, dueDate));

    /// <summary>リマインダーを変える。null ならリマインダーを外す。</summary>
    [RelayCommand]
    private Task SetReminderAsync(DateTimeOffset? reminderAt) =>
        ApplyAsync(id => taskService.SetReminderAsync(id, reminderAt));

    /// <summary>繰り返しを変える。null なら繰り返しを外す。</summary>
    [RelayCommand]
    private Task SetRecurrenceAsync(RecurrenceRule? rule) =>
        ApplyAsync(id => taskService.SetRecurrenceAsync(id, rule));

    [RelayCommand(CanExecute = nameof(CanAddStep))]
    private async Task AddStepAsync()
    {
        var title = NewStepTitle.Trim();
        if (title.Length == 0)
        {
            return;
        }

        NewStepTitle = "";
        try
        {
            var step = await taskService.AddStepAsync(TaskId, title);
            Steps.Add(new TaskStepViewModel(step));
        }
        catch when (NewStepTitle.Length == 0)
        {
            // 足せなかったときは、入力を戻す（続けて次を入力していたら、そちらを残す）
            NewStepTitle = title;
            throw;
        }
    }

    private bool CanAddStep() => !string.IsNullOrWhiteSpace(NewStepTitle);

    [RelayCommand]
    private async Task ToggleStepCompletedAsync(TaskStepViewModel? step)
    {
        if (step is null)
        {
            return;
        }

        try
        {
            var saved = await taskService.SetStepCompletedAsync(step.Id, !step.IsCompleted);
            step.IsCompleted = saved.IsCompleted;
        }
        catch
        {
            step.RefreshIsCompleted();
            throw;
        }
    }

    /// <summary>編集中のステップのタイトルを保存する。空にしたときは元に戻す。</summary>
    [RelayCommand]
    private async Task SaveStepTitleAsync(TaskStepViewModel? step)
    {
        if (step is null)
        {
            return;
        }

        var title = step.Title.Trim();
        if (title.Length == 0)
        {
            step.Title = step.SavedTitle;
            return;
        }

        step.Title = title;
        if (title == step.SavedTitle)
        {
            return;
        }

        var previous = step.SavedTitle;
        step.SavedTitle = title;
        savingCount++;
        try
        {
            await taskService.RenameStepAsync(step.Id, title);
        }
        catch when (step.SavedTitle == title)
        {
            step.SavedTitle = previous;
            throw;
        }
        finally
        {
            savingCount--;
        }
    }

    [RelayCommand]
    private async Task DeleteStepAsync(TaskStepViewModel? step)
    {
        if (step is null)
        {
            return;
        }

        await taskService.DeleteStepAsync(step.Id);
        Steps.Remove(step);
    }

    /// <summary>タイトルを保存する。失敗したら、まだ保存していないことにする（次に保存するときに、もう一度試す）。</summary>
    private async Task ApplyTitleAsync(string title)
    {
        var previous = savedTitle;
        savedTitle = title;
        savingCount++;
        try
        {
            await ApplyAsync(id => taskService.RenameTaskAsync(id, title));
        }
        catch when (savedTitle == title)
        {
            savedTitle = previous;
            throw;
        }
        finally
        {
            savingCount--;
        }
    }

    /// <summary>メモを保存する。失敗したときは <see cref="ApplyTitleAsync"/> と同じ。</summary>
    private async Task ApplyNoteAsync(string note)
    {
        var previous = savedNote;
        savedNote = note;
        savingCount++;
        try
        {
            await ApplyAsync(id => taskService.SetNoteAsync(id, note));
        }
        catch when (savedNote == note)
        {
            savedNote = previous;
            throw;
        }
        finally
        {
            savingCount--;
        }
    }

    private async Task ApplyAsync(Func<Guid, Task<TaskItem>> update)
    {
        TaskItem model;
        try
        {
            model = await update(TaskId);
        }
        catch (KeyNotFoundException)
        {
            // 保存する前に、タスクが削除された
            return;
        }

        // 保存中に一覧を読み込み直していても、Attach で新しい項目に差し替わっているので、それを更新する
        Item.Update(model, clock.Today);
        Refresh(model);
    }

    private void Refresh(TaskItem model)
    {
        IsCompleted = model.IsCompleted;
        IsImportant = model.IsImportant;
        IsInMyDay = model.MyDayDate == clock.Today;
        DueDate = model.DueDate;
        ReminderAt = model.ReminderAt;
        Recurrence = model.Recurrence;
    }
}
