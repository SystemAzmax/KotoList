using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KotoList.Core.Abstractions;
using KotoList.Core.Domain;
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
    /// <summary>打つのが止まってから、自動で保存するまで待つ時間。</summary>
    public static readonly TimeSpan AutoSaveDelay = TimeSpan.FromSeconds(2);

    private readonly TaskService taskService;
    private readonly ITaskItemRepository items;
    private readonly ITaskStepRepository steps;
    private readonly IClock clock;
    private readonly TimeProvider time;
    private readonly SavedText savedTitle;
    private readonly SavedText savedNote;

    /// <summary>追加に失敗したステップのうち、追加欄にまだ戻していないもの（<see cref="ShowNextFailedStep"/> で、Enter を押した順に戻す）。</summary>
    private readonly List<NewStep> failedSteps = [];

    /// <summary>追加に失敗して、追加欄に戻したステップ（文字は、そのあと直されていることがある）。無ければ null。</summary>
    private NewStep? failedStepInBox;

    /// <summary>次に Enter を押したステップの番号。</summary>
    private int nextStepOrder;

    /// <summary>追加しているステップの数。</summary>
    private int addingSteps;

    /// <summary>進行中の保存の数と、すべて終わったことの知らせ（コマンドの ExecutionTask は、重ねて実行すると前のものが分からなくなる）。</summary>
    private int saving;
    private TaskCompletionSource? idle;

    /// <summary>保存が終わるたびに増える番号。読み込みの間に保存が終わったかを見分ける。</summary>
    private int savedVersion;

    /// <summary>打つのが止まるのを待っている自動の保存（<see cref="RequestAutoSave"/>）。</summary>
    private CancellationTokenSource? autoSave;

    public TaskDetailViewModel(
        TaskItemViewModel item, TaskService taskService, ITaskItemRepository items, ITaskStepRepository steps, IClock clock,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(taskService);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(time);

        this.taskService = taskService;
        this.items = items;
        this.steps = steps;
        this.clock = clock;
        this.time = time;
        Item = item;
        savedTitle = new SavedText(item.Model.Title, InputText.SingleLine);
        savedNote = new SavedText(item.Model.Note, InputText.Note);
        Title = savedTitle.Saved;
        Note = savedNote.Saved;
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

    /// <summary>
    /// 保存できなかった入力と同じ所が、ほかで変わっているときの、今の内容（空のものは除き、改行でつなぐ）。無ければ null。
    /// 利用者が <see cref="UseInputCommand"/> か <see cref="UseStoredCommand"/> で選ぶまで、その入力は保存しない。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConflict))]
    public partial string? ConflictText { get; private set; }

    public bool HasConflict => ConflictText is not null;

    /// <summary>タイトルかメモに、保存していない変更があるか。</summary>
    public bool HasUnsavedChanges => savedTitle.Differs(Title) || savedNote.Differs(Note);

    /// <summary>
    /// 入力した文字（ステップのタイトルと、追加に失敗したステップも）が、まだ保存されていないか。
    /// 保存している途中も含む（失敗するかもしれないため）。
    /// </summary>
    internal bool HasUnsavedInput =>
        savedTitle.HasInput(Title)
        || savedNote.HasInput(Note)
        || Steps.Any(s => s.HasUnsavedInput)
        || addingSteps > 0
        || HasFailedStep;

    private bool HasFailedStep => failedSteps.Count > 0 || HasFailedStepInBox;

    private bool HasFailedStepInBox => failedStepInBox is not null && !string.IsNullOrWhiteSpace(NewStepTitle);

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
    /// 同期の前に、編集中のタイトルとメモを保存する。入力の途中でも呼ばれるので、表示している文字は変えない
    /// （前後の空白を取った値や元のタイトルを入れると、入力中の文字やカーソルが動くため）。空のタイトルは保存しない。
    /// </summary>
    internal async Task SaveTextForSyncAsync()
    {
        try
        {
            var title = Title.Trim();
            if (title.Length > 0)
            {
                await ApplyTitleAsync(title);
            }

            await ApplyNoteAsync(Note);
        }
        catch (UnsavedInputConflictException)
        {
            // 詳細ペインに、どちらを使うか選ぶ案内が出る。同期は続ける
        }
    }

    partial void OnTitleChanged(string value) => RequestAutoSave();

    partial void OnNoteChanged(string value) => RequestAutoSave();

    private TaskStepViewModel CreateStep(TaskStep model)
    {
        var step = new TaskStepViewModel(model);
        step.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TaskStepViewModel.Title))
            {
                RequestAutoSave();
            }
        };
        return step;
    }

    /// <summary>
    /// 打つのが止まったら保存するよう予約する。待っている間にまた打ったら、そこから待ち直す。
    /// 入力欄にカーソルがあるまま Windows やアプリが終わると、編集を終えたときの保存が行われず、入力が消えるため。
    /// </summary>
    private void RequestAutoSave()
    {
        autoSave?.Cancel();
        autoSave = new CancellationTokenSource();
        AutoSaveAfterDelay(autoSave.Token);
    }

    /// <summary>自動の保存の予約をやめる（詳細ペインを閉じるとき。残っている入力は、閉じる側が保存する）。</summary>
    internal void CancelAutoSave() => autoSave?.Cancel();

    private async void AutoSaveAfterDelay(CancellationToken ct)
    {
        try
        {
            await Task.Delay(AutoSaveDelay, time, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await AutoSaveAsync();
    }

    /// <summary>
    /// 編集中のタイトル、メモ、ステップのタイトルを保存する。入力の途中なので、表示している文字は変えず、空のタイトルは保存しない。
    /// 失敗しても知らせない（入力は残り、編集を終えたときにもう一度保存する）。
    /// </summary>
    private async Task AutoSaveAsync()
    {
        ExceptionDispatchInfo? error = null;
        async Task TrySaveAsync(Func<Task> save)
        {
            try
            {
                await save();
            }
            catch (Exception ex)
            {
                // 保存している間に編集を終えていたか、想定していない失敗。ほかの欄も保存してから知らせる
                error ??= ExceptionDispatchInfo.Capture(ex);
            }
        }

        if (!string.IsNullOrWhiteSpace(Title) && savedTitle.Differs(Title))
        {
            await TrySaveAsync(() => ApplyTitleAsync(Title, isQuiet: true));
        }

        if (savedNote.Differs(Note))
        {
            await TrySaveAsync(() => ApplyNoteAsync(Note, isQuiet: true));
        }

        foreach (var step in Steps.Where(s => !string.IsNullOrWhiteSpace(s.Title) && s.SavedTitle.Differs(s.Title)).ToList())
        {
            await TrySaveAsync(() => ApplyStepTitleAsync(step, step.Title, isQuiet: true));
        }

        error?.Throw();
    }

    /// <summary>
    /// 読み込んだステップを反映する。項目は作り直さずに ID で合わせ、編集中のステップのタイトルは残す
    /// （作り直すと、入力中の欄が消えてフォーカスが外れるため。同期の形式 3.10）。
    /// </summary>
    private void AcceptSteps(IReadOnlyList<TaskStep> loaded)
    {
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
                Steps.Insert(i, CreateStep(step));
                continue;
            }

            var shown = Steps[index];
            shown.Title = shown.SavedTitle.Receive(shown.Title, step.Title, allowsEmpty: false) ?? shown.Title;
            shown.IsCompleted = step.IsCompleted;
            if (index != i)
            {
                Steps.Move(index, i);
            }
        }
    }

    /// <summary>今の内容を読み込み直す。まだ保存していない入力は残す（保存できなかった入力を、もう一度出すとき）。</summary>
    [RelayCommand]
    private Task ReloadKeepingInputAsync() => RefreshStoredAsync();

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
        IReadOnlyList<TaskStep> loaded;
        int changes;
        do
        {
            changes = taskService.ChangeVersion;
            loaded = await steps.GetByTaskAsync(TaskId);
        }
        while (changes != taskService.ChangeVersion); // 読んでいる間に変更が終わったら、読み直す

        Steps.Clear();
        foreach (var step in loaded)
        {
            Steps.Add(CreateStep(step));
        }
    }

    /// <summary>編集中のタイトルを保存する。空にしたときは元に戻す。</summary>
    [RelayCommand]
    private async Task SaveTitleAsync()
    {
        var title = Title.Trim();
        if (title.Length == 0)
        {
            Title = savedTitle.Revert();
            UpdateConflict();
            return;
        }

        Title = title;
        await ApplyTitleAsync(title);
    }

    /// <summary>編集中のメモを保存する。</summary>
    [RelayCommand]
    private Task SaveNoteAsync() => ApplyNoteAsync(Note);

    /// <summary>
    /// 編集中のタイトル、メモ、ステップのタイトルを保存する（別のタスクに切り替えるときなど）。
    /// 消えていたステップの入力は、保存する先が無いので、ステップごと外す。
    /// </summary>
    [RelayCommand]
    private Task SaveChangesAsync() => TrackSavingAsync(SaveAllAsync);

    private async Task SaveAllAsync()
    {
        try
        {
            await SaveTitleAsync();
            await SaveNoteAsync();
            foreach (var step in Steps.Where(s => s.HasUnsavedInput).ToList())
            {
                try
                {
                    await SaveStepTitleAsync(step);
                }
                catch (KeyNotFoundException)
                {
                    Steps.Remove(step);
                }
            }
        }
        catch
        {
            // まだ試していないものも、次に保存する前に、ほかで変わっていないかを確かめる
            savedTitle.MarkFailed(Title);
            savedNote.MarkFailed(Note);
            foreach (var step in Steps)
            {
                step.SavedTitle.MarkFailed(step.Title);
            }

            throw;
        }
    }

    /// <summary>
    /// 保存を行い、その間は「保存の途中」にする（<see cref="WhenSavedAsync"/>）。
    /// 結果の反映も <paramref name="save"/> の中で行う（待っている側が、反映する前の状態を見ないように）。
    /// </summary>
    private async Task TrackSavingAsync(Func<Task> save)
    {
        if (saving++ == 0)
        {
            idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        try
        {
            await save();
        }
        finally
        {
            UpdateConflict();
            savedVersion++;
            if (--saving == 0)
            {
                idle!.SetResult();
            }
        }
    }

    /// <summary>進行中の保存が、すべて終わるのを待つ（失敗しても例外にしない）。</summary>
    internal async Task WhenSavedAsync()
    {
        while (saving > 0)
        {
            await idle!.Task;
        }
    }

    /// <summary>
    /// データベースの今の内容を読み込んで、表示に反映する（同期のあと、開き直したとき、残っている入力を保存する前）。
    /// 編集中や保存できていない入力は残す（同期の形式 3.10）。
    /// </summary>
    /// <returns>タスクがまだあるか。false なら、入力を残しても保存する先が無い。</returns>
    internal async Task<bool> RefreshStoredAsync()
    {
        while (true)
        {
            var version = savedVersion;
            var changes = taskService.ChangeVersion;
            if (await items.GetAsync(TaskId) is not { } model)
            {
                return false;
            }

            var loaded = await steps.GetByTaskAsync(TaskId);
            if (version != savedVersion || changes != taskService.ChangeVersion)
            {
                // 読み込んでいる間に保存や変更が終わった。読んだのは保存の前の内容かもしれないので、読み直す
                continue;
            }

            Title = savedTitle.Receive(Title, model.Title, allowsEmpty: false) ?? Title;
            Note = savedNote.Receive(Note, model.Note, allowsEmpty: true) ?? Note;
            AcceptSteps(loaded);
            Item.Update(model, clock.Today);
            Refresh(model);
            UpdateConflict();
            ShowNextFailedStep();
            return true;
        }
    }

    /// <summary>
    /// 閉じたあとに残っている入力を、すべて保存する。保存している途中なら、終わるのを待ち、失敗していたらもう一度保存する。
    /// </summary>
    /// <returns>タスクがまだあるか。</returns>
    /// <exception cref="UnsavedInputConflictException">同じ所がほかで変わっていて、利用者が選ぶまで保存できない。</exception>
    internal async Task<bool> SaveRemainingInputAsync()
    {
        await WhenSavedAsync();
        if (!await RefreshStoredAsync())
        {
            return false;
        }

        await SaveChangesAsync();
        while (HasFailedStep)
        {
            if (HasFailedStepInBox)
            {
                await AddStepAsync();
            }
            else
            {
                // 追加欄には、まだ追加していない次の入力がある
                var step = failedSteps[0];
                failedSteps.RemoveAt(0);
                await AddStepAsync(step);
            }
        }

        return HasConflict ? throw new UnsavedInputConflictException() : true;
    }

    /// <summary>ほかで変わった内容の代わりに、入力した内容を使う。</summary>
    [RelayCommand]
    private async Task UseInputAsync()
    {
        savedTitle.UseInput();
        savedNote.UseInput();
        foreach (var step in Steps)
        {
            step.SavedTitle.UseInput();
        }

        UpdateConflict();
        await SaveChangesAsync();
    }

    /// <summary>入力した内容をやめて、ほかで変わった今の内容にする。</summary>
    [RelayCommand]
    private void UseStored()
    {
        Title = savedTitle.UseStored() ?? Title;
        Note = savedNote.UseStored() ?? Note;
        foreach (var step in Steps)
        {
            step.Title = step.SavedTitle.UseStored() ?? step.Title;
        }

        UpdateConflict();
    }

    private void UpdateConflict()
    {
        var conflicts = new[] { savedTitle.Conflict, savedNote.Conflict }
            .Concat(Steps.Select(s => s.SavedTitle.Conflict))
            .OfType<string>()
            .ToList();
        ConflictText = conflicts.Count == 0 ? null : string.Join("\n", conflicts.Where(c => c.Length > 0));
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
            ShowNextFailedStep();
            return;
        }

        var order = failedStepInBox?.Order ?? nextStepOrder++;
        NewStepTitle = "";
        await AddStepAsync(new NewStep(order, title));
    }

    private Task AddStepAsync(NewStep newStep) => TrackSavingAsync(async () =>
    {
        addingSteps++;
        try
        {
            var step = await taskService.AddStepAsync(TaskId, newStep.Title);

            // 終わるのを待つ間に、読み込み直して、もう出ていることがある
            if (IndexOfStep(step.Id) < 0)
            {
                Steps.Add(CreateStep(step));
            }
        }
        catch (Exception ex)
        {
            OperationError.MarkAsInput(ex);

            // 続けて失敗すると、届く順が前後することがあるので、Enter を押した順に並べる
            failedSteps.Add(newStep);
            failedSteps.Sort((x, y) => x.Order.CompareTo(y.Order));
            throw;
        }
        finally
        {
            addingSteps--;
            ShowNextFailedStep();
        }
    });

    /// <summary>追加欄が空いていて、追加の途中でもなければ、足せなかった入力を 1 つ戻す（次を入力していたら、そちらを残す）。</summary>
    private void ShowNextFailedStep()
    {
        if (addingSteps == 0 && failedSteps.Count > 0 && string.IsNullOrWhiteSpace(NewStepTitle))
        {
            var step = failedSteps[0];
            failedSteps.RemoveAt(0);
            NewStepTitle = step.Title;
            failedStepInBox = step;
        }
    }

    partial void OnNewStepTitleChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            // 戻した入力を消した。このあとの入力は、まだ追加していない新しいもの
            failedStepInBox = null;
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
            await TrackSavingAsync(async () =>
                step.IsCompleted = (await taskService.SetStepCompletedAsync(step.Id, !step.IsCompleted)).IsCompleted);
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
            step.Title = step.SavedTitle.Revert();
            UpdateConflict();
            return;
        }

        step.Title = title;
        await ApplyStepTitleAsync(step, title);
    }

    private Task ApplyStepTitleAsync(TaskStepViewModel step, string title, bool isQuiet = false) =>
        TrackSavingAsync(() => step.SavedTitle.SaveAsync(
            title,
            async () => (await steps.GetAsync(step.Id))?.Title,
            async () => (await taskService.RenameStepAsync(step.Id, title)).Title,
            isQuiet));

    [RelayCommand]
    private async Task DeleteStepAsync(TaskStepViewModel? step)
    {
        if (step is null)
        {
            return;
        }

        await TrackSavingAsync(async () =>
        {
            await taskService.DeleteStepAsync(step.Id);
            Steps.Remove(step);
        });
    }

    private Task ApplyTitleAsync(string title, bool isQuiet = false) => ApplyTextAsync(
        savedTitle, title, t => t.Title, id => taskService.RenameTaskAsync(id, title), isQuiet);

    private Task ApplyNoteAsync(string note, bool isQuiet = false) => ApplyTextAsync(
        savedNote, note, t => t.Note ?? "", id => taskService.SetNoteAsync(id, note), isQuiet);

    private Task ApplyTextAsync(
        SavedText saved, string text, Func<TaskItem, string> getText, Func<Guid, Task<TaskItem>> update, bool isQuiet) =>
        TrackSavingAsync(() => saved.SaveAsync(
            text,
            async () => await items.GetAsync(TaskId) is { } current ? getText(current) : null,
            async () => await ApplyAsync(update) is { } model ? getText(model) : text,
            isQuiet));

    /// <returns>変えたあとのタスク。タスクが削除されていたら null。</returns>
    private async Task<TaskItem?> ApplyAsync(Func<Guid, Task<TaskItem>> update)
    {
        TaskItem model;
        try
        {
            model = await update(TaskId);
        }
        catch (KeyNotFoundException)
        {
            // 保存する前に、タスクが削除された
            return null;
        }

        // 保存中に一覧を読み込み直していても、Attach で新しい項目に差し替わっているので、それを更新する
        Item.Update(model, clock.Today);
        Refresh(model);
        return model;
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

    /// <summary>追加欄で Enter を押したステップ。</summary>
    /// <param name="Order">Enter を押した順の番号（失敗して、もう一度追加するときも変えない）。</param>
    private sealed record NewStep(int Order, string Title);
}
