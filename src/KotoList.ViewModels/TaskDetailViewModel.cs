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

        savedTitle = title;
        await ApplyAsync(id => taskService.RenameTaskAsync(id, title));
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

        savedNote = note;
        await ApplyAsync(id => taskService.SetNoteAsync(id, note));
    }

    /// <summary>編集中のタイトルとメモを保存する（別のタスクに切り替えるときなど）。</summary>
    [RelayCommand]
    private async Task SaveChangesAsync()
    {
        await SaveTitleAsync();
        await SaveNoteAsync();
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
        var step = await taskService.AddStepAsync(TaskId, title);
        Steps.Add(new TaskStepViewModel(step));
    }

    private bool CanAddStep() => !string.IsNullOrWhiteSpace(NewStepTitle);

    [RelayCommand]
    private async Task ToggleStepCompletedAsync(TaskStepViewModel? step)
    {
        if (step is null)
        {
            return;
        }

        var saved = await taskService.SetStepCompletedAsync(step.Id, !step.IsCompleted);
        step.IsCompleted = saved.IsCompleted;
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

        step.SavedTitle = title;
        await taskService.RenameStepAsync(step.Id, title);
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
