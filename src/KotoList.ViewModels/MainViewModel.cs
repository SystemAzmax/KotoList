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
/// メイン画面（ナビゲーション、タスク一覧、詳細ペイン。設計書 8 章）。
/// </summary>
public sealed partial class MainViewModel(
    ITaskListRepository lists,
    ITaskItemRepository items,
    ITaskStepRepository steps,
    TaskService taskService,
    IAppSettings settings,
    ISoundEffects sounds,
    IClock clock,
    TimeProvider time) : ObservableObject
{
    /// <summary>アプリを終わる前の保存を、続けて試す回数の上限。</summary>
    private const int ExitSaveAttempts = 5;

    private readonly TaskCompletionSource initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Guid defaultListId;
    private int loadVersion;
    private int listLoadVersion;

    /// <summary>
    /// 閉じた詳細ペインのうち、入力した文字をまだ保存できていないもの（タスクの ID ごと）。
    /// 保存に失敗しても入力が消えないよう、そのタスクをもう一度開いたときに、ここから戻す。
    /// </summary>
    private readonly Dictionary<Guid, TaskDetailViewModel> unsavedDetails = [];

    /// <summary>追加している途中のタスク（Enter を押した順）。</summary>
    private readonly List<NewTask> addingTasks = [];

    /// <summary>追加に失敗して、まだ追加欄に戻していないタスク（Enter を押した順）。</summary>
    private readonly List<NewTask> failedTasks = [];

    /// <summary>追加に失敗して、追加欄に戻したタスク（文字は、そのあと直されていることがある）。無ければ null。</summary>
    private NewTask? failedTaskInBox;

    /// <summary>次に Enter を押したタスクの番号。</summary>
    private int nextTaskOrder;

    /// <summary>追加の途中のタスクが無くなると終わる。</summary>
    private TaskCompletionSource? tasksAdded;

    /// <summary>表示中の一覧を読み込んだときの「今日」。まだ読み込んでいなければ null。</summary>
    private DateOnly? loadedToday;

    /// <summary>スマートリスト（今日の予定、重要、予定、すべて、完了済み）。</summary>
    public ObservableCollection<NavItemViewModel> SmartLists { get; } =
    [
        NavItemViewModel.ForSmartList(SmartListKind.MyDay),
        NavItemViewModel.ForSmartList(SmartListKind.Important),
        NavItemViewModel.ForSmartList(SmartListKind.Planned),
        NavItemViewModel.ForSmartList(SmartListKind.All),
        NavItemViewModel.ForSmartList(SmartListKind.Completed),
    ];

    /// <summary>ユーザーのリスト。</summary>
    public ObservableCollection<NavItemViewModel> Lists { get; } = [];

    /// <summary>未完了のタスク。</summary>
    public ObservableCollection<TaskItemViewModel> ActiveTasks { get; } = [];

    /// <summary>完了済みのタスク（折りたたんで表示する）。</summary>
    public ObservableCollection<TaskItemViewModel> CompletedTasks { get; } = [];

    /// <summary>選んでいるリスト。検索中は null。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAddTask))]
    [NotifyPropertyChangedFor(nameof(CanReorderTasks))]
    [NotifyCanExecuteChangedFor(nameof(AddTaskCommand))]
    public partial NavItemViewModel? SelectedNavItem { get; set; }

    /// <summary>詳細ペインに表示するタスク。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    public partial TaskItemViewModel? SelectedTask { get; set; }

    /// <summary>詳細ペインの内容。<see cref="SelectedTask"/> に合わせて作る。</summary>
    [ObservableProperty]
    public partial TaskDetailViewModel? Detail { get; private set; }

    /// <summary>タスク追加欄の入力。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddTaskCommand))]
    public partial string NewTaskTitle { get; set; } = "";

    /// <summary>検索中のキーワード。検索中でなければ null。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching))]
    public partial string? SearchKeyword { get; set; }

    [ObservableProperty]
    public partial int CompletedCount { get; set; }

    /// <summary>
    /// チェックを入れたが、まだ完了済みに移していないタスクの数（表示中の一覧の中で）。
    /// 1 以上のとき「完了したタスクを片付ける」を出す。
    /// </summary>
    [ObservableProperty]
    public partial int PendingCompletedCount { get; set; }

    public bool IsSearching => SearchKeyword is not null;

    /// <summary>タスクを追加できるか（完了済みと検索結果には追加できない）。</summary>
    public bool CanAddTask => SelectedNavItem is not null && SelectedNavItem.SmartList != SmartListKind.Completed;

    /// <summary>
    /// タスクを並べ替えられるか（ユーザーのリストを表示しているときだけ。
    /// スマートリストと検索結果は、別々のリストのタスクが混ざるので並べ替えない）。
    /// </summary>
    public bool CanReorderTasks => SelectedNavItem?.ListId is not null;

    /// <summary>詳細ペインを開いているか。false にすると選択を解除する。</summary>
    public bool IsDetailOpen
    {
        get => SelectedTask is not null;
        set
        {
            if (!value)
            {
                SelectedTask = null;
            }
        }
    }

    /// <summary>閉じた詳細ペインに、保存できていない入力が残っているか（そのタスクを開き直すと出る）。</summary>
    public bool HasUnsavedInputInClosedDetails => UnsavedInputTitles.Count > 0;

    /// <summary>閉じた詳細ペインに、保存できていない入力が残っているタスクのタイトル（利用者に知らせるため）。</summary>
    public IReadOnlyList<string> UnsavedInputTitles
    {
        get
        {
            ForgetSavedDetails();
            return unsavedDetails.Values.Select(d => d.Item.Model.Title).ToList();
        }
    }

    /// <summary>
    /// 起動時と、データを置き換えた（インポートした）あとに呼ぶ。
    /// 既定のリストを用意し、リストを読み込んで、設定の「起動時に表示するリスト」を表示する。
    /// </summary>
    /// <param name="defaultListName">既定のリストを作るときの名前（表示言語に合わせて UI 側で決める）。</param>
    public async Task InitializeAsync(string defaultListName)
    {
        var defaultList = await taskService.EnsureDefaultListAsync(defaultListName);
        defaultListId = defaultList.Id;

        // 置き換える前のリストを読んでいる途中なら、その結果は捨てる
        listLoadVersion++;
        var all = await lists.GetAllAsync();
        Lists.Clear();
        foreach (var list in all)
        {
            Lists.Add(NavItemViewModel.ForList(list));
        }

        // 設定のリストが削除されているときは「今日の予定」にする
        var startup = SmartLists.Concat(Lists).FirstOrDefault(n => n.Key == settings.StartupListKey) ?? SmartLists[0];
        if (ReferenceEquals(SelectedNavItem, startup) && !IsSearching)
        {
            // 選んでいるリストが同じだと読み込み直されないので、ここで読み込み直す
            SelectedTask = null;
            await ReloadTasksAsync();
        }
        else
        {
            SelectedNavItem = startup;
        }

        initialized.TrySetResult();
    }

    /// <summary>
    /// タスクのリストを選んで、そのタスクを詳細ペインに表示する（通知から開いたとき）。
    /// <see cref="InitializeAsync"/> の前に呼ばれたときは、初期化が終わるのを待つ。
    /// </summary>
    /// <returns>タスクを表示できたか（削除されていたら false）。</returns>
    public async Task<bool> ShowTaskAsync(Guid taskId)
    {
        await initialized.Task;

        var item = await items.GetAsync(taskId);
        if (item is null)
        {
            return false;
        }

        SearchKeyword = null;
        SelectedNavItem = Lists.FirstOrDefault(n => n.ListId == item.ListId) ?? SmartLists[0];
        await ReloadTasksAsync();
        SelectedTask = ActiveTasks.Concat(CompletedTasks).FirstOrDefault(t => t.Id == taskId);
        return SelectedTask is not null;
    }

    /// <summary>
    /// 詳細ペインを閉じる。保存していないタイトルとメモと、追加の途中のタスクは、保存し終わるまで待つ
    /// （前に保存に失敗して残っているものも、もう一度保存する。アプリを起動し直すと消えるため）。
    /// </summary>
    /// <exception cref="UnsavedInputConflictException">残っている入力と同じ所がほかで変わっていて、利用者が選ぶまで保存できない。</exception>
    /// <exception cref="InvalidOperationException">保存していない入力が残っている（待つ間に、また入力されたなど）。</exception>
    public async Task CloseDetailAsync()
    {
        SelectedTask = null;
        ForgetSavedDetails();
        foreach (var unsaved in unsavedDetails.Values.ToList())
        {
            if (!await unsaved.SaveRemainingInputAsync())
            {
                unsavedDetails.Remove(unsaved.TaskId);
            }
        }

        await AddRemainingTasksAsync();

        // 入力が残っているのに、成功したことにしない（このあと再起動すると消えるため）
        if (HasUnsavedInputInClosedDetails || HasUnaddedTask)
        {
            throw new InvalidOperationException("保存していない入力が残っています。");
        }
    }

    /// <summary>Enter を押したのに、まだ追加できていないタスクのタイトル（追加の途中も含む。利用者に知らせるため）。</summary>
    public IReadOnlyList<string> UnaddedTaskTitles =>
    [
        .. HasFailedTaskInBox ? [NewTaskTitle.Trim()] : Array.Empty<string>(),
        .. failedTasks.Concat(addingTasks).OrderBy(t => t.Order).Select(t => t.Title),
    ];

    /// <summary>
    /// 保存できていない入力があるタスクのタイトル（表示中の詳細ペインと、追加できていないタスクも含む。アプリを終わると消えるもの）。
    /// </summary>
    public IReadOnlyList<string> TitlesToSaveBeforeExit =>
    [
        .. DetailsWithUnsavedInput().Select(d => d.Item.Model.Title),
        .. UnaddedTaskTitles,
    ];

    /// <summary>Enter を押したのに、まだ追加できていないタスクがあるか（追加の途中も含む。失敗するかもしれないため）。</summary>
    private bool HasUnaddedTask => addingTasks.Count > 0 || HasFailedTask;

    private bool HasFailedTask => failedTasks.Count > 0 || HasFailedTaskInBox;

    private bool HasFailedTaskInBox => failedTaskInBox is not null && !string.IsNullOrWhiteSpace(NewTaskTitle);

    /// <summary>
    /// アプリを終わる前に、残っている入力をすべて保存する。保存できないものがあっても、ほかのものは保存する。
    /// 終わるのをやめたときに続けて使えるよう、詳細ペインは開いたままにする。
    /// </summary>
    /// <exception cref="UnsavedInputConflictException">残っている入力と同じ所がほかで変わっていて、利用者が選ぶまで保存できない。</exception>
    /// <exception cref="InvalidOperationException">保存していない入力が残っている（待つ間に、何度も入力されたなど）。</exception>
    public async Task SaveInputBeforeExitAsync()
    {
        // 待つ間にまた入力されることがあるので、残っていれば、もう一度保存する
        for (var i = 0; i < ExitSaveAttempts; i++)
        {
            ExceptionDispatchInfo? error = null;
            foreach (var detail in DetailsWithUnsavedInput())
            {
                try
                {
                    if (!await detail.SaveRemainingInputAsync())
                    {
                        // タスクが削除されていて、保存する先が無い
                        if (ReferenceEquals(Detail, detail))
                        {
                            SelectedTask = null;
                        }

                        unsavedDetails.Remove(detail.TaskId);
                    }
                }
                catch (Exception ex)
                {
                    error ??= ExceptionDispatchInfo.Capture(ex);
                }
            }

            try
            {
                await AddRemainingTasksAsync();
            }
            catch (Exception ex)
            {
                error ??= ExceptionDispatchInfo.Capture(ex);
            }

            if (DetailsWithUnsavedInput().Count == 0 && !HasUnaddedTask)
            {
                return;
            }

            error?.Throw();
        }

        throw new InvalidOperationException("保存していない入力が残っています。");
    }

    private List<TaskDetailViewModel> DetailsWithUnsavedInput()
    {
        ForgetSavedDetails();
        var details = unsavedDetails.Values.ToList();
        if (Detail is { HasUnsavedInput: true } open)
        {
            details.Add(open);
        }

        return details;
    }

    /// <summary>
    /// 詳細ペインで編集中のタイトルとメモを保存する（同期の前。編集中の内容を、受け取った変更で消さないため。同期の形式 3.10）。
    /// 保存している途中なら、終わるまで待つ。
    /// </summary>
    public async Task SaveDetailChangesAsync()
    {
        if (Detail is not { } detail)
        {
            return;
        }

        await detail.WhenSavedAsync();

        // 入力の途中でも呼ばれるので、表示している文字を変えない保存の仕方にする
        await detail.SaveTextForSyncAsync();
    }

    /// <summary>
    /// 同期で受け取った変更を、リストの一覧、タスクの一覧、詳細ペインに反映する（同期の形式 3.10）。
    /// 選んでいるリストが無くなったときは「今日の予定」にする。
    /// </summary>
    public Task ReloadAfterSyncAsync() => ReloadChangedDataAsync();

    /// <summary>別のプロセス（MCP サーバー）が変えたデータを、リストの一覧、タスクの一覧、詳細ペインに反映する。</summary>
    public Task ReloadAfterExternalChangeAsync() => ReloadChangedDataAsync();

    private async Task ReloadChangedDataAsync()
    {
        await ReloadListsAsync();
        await ReloadTasksAsync();

        // 先に編集中の内容を保存していたり、一覧を読み込み直していたりすると、更新日時では変わったかを見分けられないので、必ず読み込み直す
        if (Detail is { } detail)
        {
            await detail.RefreshStoredAsync();
        }

        // 閉じた詳細ペインに残っている入力も、受け取った内容と合わせる。タスクが削除されていたら、残しておかない
        foreach (var unsaved in unsavedDetails.Values.ToList())
        {
            if (!await unsaved.RefreshStoredAsync())
            {
                unsavedDetails.Remove(unsaved.TaskId);
            }
        }
    }

    /// <summary>リストの一覧（左側）を読み込み直す。残ったリストは同じ項目のまま使い、選んでいるリストが無くなったら「今日の予定」にする。</summary>
    private async Task ReloadListsAsync()
    {
        var version = ++listLoadVersion;
        IReadOnlyList<TaskList> all;
        int changes;
        do
        {
            changes = taskService.ChangeVersion;
            all = await lists.GetAllAsync();
            if (version != listLoadVersion)
            {
                // あとから始まった読み込みに任せる
                return;
            }
        }
        while (changes != taskService.ChangeVersion); // 読んでいる間に変更が終わったら、読み直す（ReloadTasksAsync と同じ）

        if (all.FirstOrDefault(l => l.IsDefault) is { } defaultList)
        {
            // 既定のリストが 2 つになって 1 つにまとめたとき（同期の形式 3.4）は、残ったほうになる
            defaultListId = defaultList.Id;
        }

        var byId = all.ToDictionary(l => l.Id);
        foreach (var removed in Lists.Where(n => n.ListId is not { } id || !byId.ContainsKey(id)).ToList())
        {
            Lists.Remove(removed);
        }

        // 残ったリストは同じ項目のまま中身を新しくし、増えたリストは足して、並び順をそろえる
        for (var i = 0; i < all.Count; i++)
        {
            var list = all[i];
            var index = IndexOfList(list.Id);
            if (index < 0)
            {
                Lists.Insert(i, NavItemViewModel.ForList(list));
                continue;
            }

            var nav = Lists[index];
            CopyList(list, nav.List!);
            nav.Name = list.Name;
            if (index != i)
            {
                Lists.Move(index, i);
            }
        }

        if (SelectedNavItem?.ListId is { } selectedListId && !byId.ContainsKey(selectedListId))
        {
            SelectedNavItem = SmartLists[0];
        }
    }

    /// <summary>
    /// 一覧を読み込んだあとに日付が変わっていたら、表示中の一覧を読み込み直す（前面に戻ったときと、開いている間の決まった間隔で呼ぶ）。
    /// 前の日の「今日の予定」は外れ、詳細ペインのタスクが一覧から消えたら、編集中の内容を保存して詳細ペインを閉じる。
    /// </summary>
    /// <returns>読み込み直したか。</returns>
    public async Task<bool> RefreshIfDayChangedAsync()
    {
        // まだ一覧を読み込んでいなければ、初期化に任せる
        if (loadedToday is not { } loaded || loaded == clock.Today)
        {
            return false;
        }

        await ReloadTasksAsync();
        return true;
    }

    private int IndexOfList(Guid listId)
    {
        for (var i = 0; i < Lists.Count; i++)
        {
            if (Lists[i].ListId == listId)
            {
                return i;
            }
        }

        return -1;
    }

    private static void CopyList(TaskList from, TaskList to)
    {
        to.Name = from.Name;
        to.Emoji = from.Emoji;
        to.Color = from.Color;
        to.SortKey = from.SortKey;
        to.IsDefault = from.IsDefault;
        to.Source = from.Source;
        to.SourceId = from.SourceId;
        to.CreatedAt = from.CreatedAt;
        to.UpdatedAt = from.UpdatedAt;
        to.UpdatedBy = from.UpdatedBy;
    }

    partial void OnSelectedNavItemChanged(NavItemViewModel? value)
    {
        if (value is null)
        {
            return;
        }

        SearchKeyword = null;
        SelectedTask = null;
        ReloadTasksCommand.Execute(null);
    }

    partial void OnSelectedTaskChanged(TaskItemViewModel? value)
    {
        var previous = Detail;

        // 一覧を読み込み直して同じタスクの項目が新しくなっただけなら、詳細ペインはそのまま使う
        if (value is not null && previous?.TaskId == value.Id)
        {
            previous.Attach(value);
            return;
        }

        // 残っている入力は、下で保存する
        previous?.CancelAutoSave();
        ForgetSavedDetails();
        if (previous is { HasUnsavedInput: true })
        {
            unsavedDetails[previous.TaskId] = previous;
        }

        // 前に保存できなかった入力が残っているタスクなら、その詳細ペインをもう一度出す
        TaskDetailViewModel? unsaved = null;
        if (value is not null && unsavedDetails.Remove(value.Id, out unsaved))
        {
            unsaved.Attach(value);
        }

        Detail = value is null ? null : unsaved ?? new TaskDetailViewModel(value, taskService, items, steps, clock, time);

        // 前のタスクの、保存していないタイトル、メモ、ステップのタイトルを保存する
        if (previous is { HasUnsavedInput: true })
        {
            previous.SaveChangesCommand.Execute(null);
        }

        if (unsaved is null)
        {
            Detail?.LoadStepsCommand.Execute(null);
        }
        else
        {
            // 一覧の項目は古いことがあるので、データベースの今の内容と合わせる
            unsaved.ReloadKeepingInputCommand.Execute(null);
        }

        if (Detail is { } opened && taskService.HasPendingChanges)
        {
            RefreshAfterPendingChanges(opened);
        }
    }

    /// <summary>進行中の変更が終わってから、開いた詳細ペインをデータベースの今の内容に合わせる（<see cref="ReloadAfterPendingChanges"/> と同じ理由）。</summary>
    private async void RefreshAfterPendingChanges(TaskDetailViewModel opened)
    {
        await taskService.WhenChangesFinishedAsync();
        await (opened.LoadStepsCommand.ExecutionTask ?? Task.CompletedTask);
        if (ReferenceEquals(Detail, opened))
        {
            await opened.RefreshStoredAsync();
        }
    }

    /// <summary>あとから保存できた（または、タスクが無くなった）詳細ペインを忘れる。</summary>
    private void ForgetSavedDetails()
    {
        foreach (var saved in unsavedDetails.Where(d => !d.Value.HasUnsavedInput).Select(d => d.Key).ToList())
        {
            unsavedDetails.Remove(saved);
        }
    }

    /// <summary>表示中の一覧（リスト、スマートリスト、検索結果）を読み込み直す。</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ReloadTasksAsync() => ReloadTasksAsync(onlyIfChanged: false);

    /// <param name="onlyIfChanged">表示している内容と同じなら、一覧を作り直さない（スクロールの位置やフォーカスを動かさないため）。</param>
    private async Task ReloadTasksAsync(bool onlyIfChanged)
    {
        var version = ++loadVersion;
        var today = clock.Today;

        IReadOnlyList<TaskItem> loaded;
        int changes;
        bool hasPendingChanges;
        do
        {
            changes = taskService.ChangeVersion;
            loaded = await LoadShownTasksAsync(today);

            // 読み込み中に別のリストが選ばれたら、古い結果は捨てる
            if (version != loadVersion)
            {
                return;
            }

            // 番号を比べる前に見る（逆にすると、間に終わった変更を見落とす）
            hasPendingChanges = taskService.HasPendingChanges;
        }
        while (changes != taskService.ChangeVersion); // 読んでいる間に変更が終わった。読んだのは変える前の内容かもしれないので、読み直す

        ShowTasks(loaded, today, onlyIfChanged);
        if (hasPendingChanges)
        {
            // 一覧に入れたあとに始める（先に始めると、すぐ終わったときに、新しい内容を上の古い内容で上書きする）
            ReloadAfterPendingChanges(version);
        }
    }

    /// <summary>読んだタスクを、表示中の一覧に入れる。</summary>
    private void ShowTasks(IReadOnlyList<TaskItem> loaded, DateOnly today, bool onlyIfChanged)
    {
        // その場に残しているタスク（同期でほかの端末から受け取ったものも）は、未完了のタスクと並べて出す。
        // スマートリストの「完了済み」では、すべて完了済みの側に出す
        var keepInPlace = SelectedNavItem?.SmartList != SmartListKind.Completed || SearchKeyword is not null;
        var groups = loaded.ToLookup(item => item.IsCompleted && !(keepInPlace && item.StaysInPlace));
        if (onlyIfChanged && loadedToday == today && IsShown(ActiveTasks, groups[false]) && IsShown(CompletedTasks, groups[true]))
        {
            return;
        }

        loadedToday = today;
        var selectedId = SelectedTask?.Id;
        ActiveTasks.Clear();
        CompletedTasks.Clear();
        foreach (var item in groups[false])
        {
            ActiveTasks.Add(new TaskItemViewModel(item, today));
        }

        foreach (var item in groups[true])
        {
            CompletedTasks.Add(new TaskItemViewModel(item, today));
        }

        // 閉じた詳細ペインでまだ保存しているものがあれば、保存したときに新しい項目のほうを更新させる
        foreach (var shown in ActiveTasks.Concat(CompletedTasks))
        {
            if (unsavedDetails.TryGetValue(shown.Id, out var unsaved))
            {
                unsaved.Attach(shown);
            }
        }

        CompletedCount = CompletedTasks.Count;
        PendingCompletedCount = groups[false].Count(item => item.IsCompleted);
        SelectedTask = selectedId is null
            ? null
            : ActiveTasks.Concat(CompletedTasks).FirstOrDefault(t => t.Id == selectedId);
    }

    /// <summary>
    /// 進行中の変更（ほかのプロセスを待っているものなど）が終わってから、一覧をもう一度読む。読んだのは、変える前の内容のため。
    /// 一覧を読んだ側は待たせない。失敗は、コマンドの失敗と同じように画面に届く。
    /// </summary>
    private async void ReloadAfterPendingChanges(int version)
    {
        await taskService.WhenChangesFinishedAsync();
        if (version == loadVersion)
        {
            await ReloadTasksAsync(onlyIfChanged: true);
        }
    }

    private static bool IsShown(IReadOnlyList<TaskItemViewModel> shown, IEnumerable<TaskItem> loaded) =>
        shown.Select(t => ContentOf(t.Model)).SequenceEqual(loaded.Select(ContentOf));

    /// <summary>
    /// 画面に出す内容（同じかを比べるため）。更新日時は含めない（データベースに入れると細かい桁が切り捨てられ、同じ内容でも違う値になる）。
    /// </summary>
    private static object ContentOf(TaskItem t) =>
        (t.Id, t.ListId, t.Title, t.Note, t.SortKey,
            (t.IsCompleted, t.StaysInPlace, t.IsImportant, t.MyDayDate, t.DueDate, t.ReminderAt, t.Recurrence));

    /// <summary>表示中の一覧のタスクを読む。</summary>
    private async Task<IReadOnlyList<TaskItem>> LoadShownTasksAsync(DateOnly today)
    {
        if (SearchKeyword is { } keyword)
        {
            return await items.SearchAsync(keyword);
        }

        if (SelectedNavItem?.SmartList is { } kind)
        {
            return await items.GetSmartListAsync(kind, today);
        }

        return SelectedNavItem?.ListId is { } listId ? await items.GetByListAsync(listId) : [];
    }

    /// <summary>タスクを追加したとき（画面で、追加したタスクまでスクロールするため）。</summary>
    public event EventHandler<TaskItemViewModel>? TaskAdded;

    [RelayCommand(CanExecute = nameof(CanExecuteAddTask))]
    private async Task AddTaskAsync()
    {
        var nav = SelectedNavItem;
        var title = NewTaskTitle.Trim();
        if (title.Length == 0)
        {
            ShowNextFailedTask();
            return;
        }

        if (nav is null)
        {
            return;
        }

        // 先に空にする。終わるのを待つ間に、同じものを 2 回追加したり、次の入力を消したりしないため
        var order = failedTaskInBox?.Order ?? nextTaskOrder++;
        NewTaskTitle = "";

        // スマートリストで追加したタスクは既定のリストに入れ、そのスマートリストに出るようにする
        var item = await AddTaskAsync(
            new NewTask(
                order,
                nav.ListId,
                title,
                AddToMyDay: nav.SmartList == SmartListKind.MyDay,
                IsImportant: nav.SmartList == SmartListKind.Important,
                DueDate: nav.SmartList == SmartListKind.Planned ? clock.Today : null));

        if (!ReferenceEquals(SelectedNavItem, nav) || (nav.ListId is { } listId && item.ListId != listId))
        {
            // 待つ間に別の一覧に変わったか、リストが削除されて既定のリストに入った。
            // 今の一覧にも出るタスクかもしれないので読み込み直す（見ている所は動かさない）
            await ReloadTasksAsync();
            return;
        }

        // 入力欄が一覧の下にあるので、末尾に足す（TaskService も末尾のキーにしている）
        // スマートリストは期限やリストをまたいだ順に並べるので、読み込み直して本来の位置に出す
        if (nav.SmartList is not null)
        {
            await ReloadTasksAsync();
            if (ActiveTasks.FirstOrDefault(t => t.Id == item.Id) is { } shown)
            {
                TaskAdded?.Invoke(this, shown);
            }

            return;
        }

        // 終わるのを待つ間に、読み込み直して、もう出ていることがある
        var added = ActiveTasks.FirstOrDefault(t => t.Id == item.Id);
        if (added is null)
        {
            added = new TaskItemViewModel(item, clock.Today);
            ActiveTasks.Add(added);
        }

        TaskAdded?.Invoke(this, added);
    }

    /// <summary>タスクを追加する。終わるまでは「追加の途中」とし、失敗したら、もう一度試せるように残す。</summary>
    private async Task<TaskItem> AddTaskAsync(NewTask task)
    {
        if (addingTasks.Count == 0)
        {
            tasksAdded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        addingTasks.Add(task);
        try
        {
            return await taskService.AddTaskAsync(
                task.ListId ?? defaultListId, task.Title, task.AddToMyDay, task.IsImportant, task.DueDate);
        }
        catch (Exception ex)
        {
            OperationError.MarkAsInput(ex);

            // 続けて失敗すると、届く順が前後することがあるので、Enter を押した順に並べる
            failedTasks.Add(task);
            failedTasks.Sort((x, y) => x.Order.CompareTo(y.Order));
            throw;
        }
        finally
        {
            addingTasks.Remove(task);
            ShowNextFailedTask();
            if (addingTasks.Count == 0)
            {
                tasksAdded!.SetResult();
            }
        }
    }

    /// <summary>
    /// 追加の途中のタスクが終わるのを待ち、失敗して残っているものを、Enter を押したときの追加先にもう一度追加する。
    /// Enter を押していない文字は追加しない。
    /// </summary>
    private async Task AddRemainingTasksAsync()
    {
        while (addingTasks.Count > 0)
        {
            await tasksAdded!.Task;
        }

        if (!HasFailedTask)
        {
            return;
        }

        var added = false;
        try
        {
            while (HasFailedTask)
            {
                NewTask task;
                if (HasFailedTaskInBox)
                {
                    task = failedTaskInBox! with { Title = NewTaskTitle.Trim() };
                    NewTaskTitle = "";
                }
                else
                {
                    // 追加欄には、まだ Enter を押していない次の入力がある
                    task = failedTasks[0];
                    failedTasks.RemoveAt(0);
                }

                await AddTaskAsync(task);
                added = true;
            }
        }
        finally
        {
            // 途中で失敗しても、追加できたものは一覧に出す
            if (added)
            {
                await ReloadTasksAsync();
            }
        }
    }

    /// <summary>追加欄が空いていて、追加の途中でもなければ、追加できなかったタスクを 1 つ戻す（次を入力していたら、そちらを残す）。</summary>
    private void ShowNextFailedTask()
    {
        if (addingTasks.Count == 0 && failedTasks.Count > 0 && string.IsNullOrWhiteSpace(NewTaskTitle))
        {
            var task = failedTasks[0];
            failedTasks.RemoveAt(0);
            NewTaskTitle = task.Title;
            failedTaskInBox = task;
        }
    }

    partial void OnNewTaskTitleChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            // 戻したタスクを消した。このあとの入力は、まだ追加していない新しいもの
            failedTaskInBox = null;
        }
    }

    private bool CanExecuteAddTask() => CanAddTask && !string.IsNullOrWhiteSpace(NewTaskTitle);

    [RelayCommand]
    private async Task ToggleCompletedAsync(TaskItemViewModel? task)
    {
        if (task is null)
        {
            return;
        }

        var completed = !task.Model.IsCompleted;
        if (completed && settings.PlayCompletionSound)
        {
            sounds.PlayTaskCompleted();
        }

        // 設定がオフなら、その場に残す（繰り返しのタスクは、次の回をその場所に作るので、残さずにすぐ移す。TaskService が決める）
        await taskService.SetCompletedAsync(task.Id, completed, staysInPlace: !settings.MoveCompletedTasksImmediately);
        await ReloadTasksAsync();
    }

    /// <summary>
    /// 「完了したタスクを片付ける」。その場に残しているタスクを、すべてのリストで完了済みに移す（同期で、ほかの端末でも移る）。
    /// </summary>
    [RelayCommand]
    private async Task MovePendingCompletedTasksAsync()
    {
        await taskService.MoveStayingInPlaceTasksAsync();
        await ReloadTasksAsync();
    }

    [RelayCommand]
    private async Task ToggleImportantAsync(TaskItemViewModel? task)
    {
        if (task is null)
        {
            return;
        }

        await taskService.SetImportantAsync(task.Id, !task.Model.IsImportant);
        await ReloadTasksAsync();
    }

    [RelayCommand]
    private async Task ToggleMyDayAsync(TaskItemViewModel? task)
    {
        if (task is null)
        {
            return;
        }

        await taskService.SetMyDayAsync(task.Id, !task.IsInMyDay);
        await ReloadTasksAsync();
    }

    /// <summary>タスクを削除する。確認は呼び出す側（UI）で行う。</summary>
    [RelayCommand]
    private async Task DeleteTaskAsync(TaskItemViewModel? task)
    {
        if (task is null)
        {
            return;
        }

        await taskService.DeleteTaskAsync(task.Id);
        if (SelectedTask?.Id == task.Id)
        {
            SelectedTask = null;
        }

        await ReloadTasksAsync();
    }

    /// <summary>
    /// 表示している完了済みのタスクを、すべて削除する。確認は呼び出す側（UI）で行う。
    /// スマートリストの「完了済み」では、すべてのリストの完了済みのタスクが対象になる。
    /// </summary>
    [RelayCommand]
    private async Task DeleteCompletedTasksAsync()
    {
        var ids = CompletedTasks.Select(t => t.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        await taskService.DeleteTasksAsync(ids);
        if (SelectedTask is { } selected && ids.Contains(selected.Id))
        {
            SelectedTask = null;
        }

        await ReloadTasksAsync();
    }

    /// <summary>リストを作って、それを選ぶ。</summary>
    [RelayCommand]
    private async Task CreateListAsync(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var list = await taskService.CreateListAsync(name);

        // 終わるのを待つ間に、読み込み直して、もう出ていることがある
        var index = IndexOfList(list.Id);
        var nav = index < 0 ? NavItemViewModel.ForList(list) : Lists[index];
        if (index < 0)
        {
            Lists.Add(nav);
        }

        SelectedNavItem = nav;
    }

    /// <summary>
    /// リストの名前を変える（既定のリストも変えられる）。名前を入れる画面は呼び出す側（UI）で出す。
    /// スマートリスト、空の名前、今と同じ名前のときは何もしない。
    /// </summary>
    /// <returns>名前を変えたか。</returns>
    public async Task<bool> RenameListAsync(NavItemViewModel nav, string? name)
    {
        ArgumentNullException.ThrowIfNull(nav);

        var trimmed = name?.Trim();
        if (nav.List is not { } list || string.IsNullOrEmpty(trimmed) || trimmed == list.Name)
        {
            return false;
        }

        var renamed = await taskService.RenameListAsync(list.Id, trimmed);
        list.Name = renamed.Name;
        nav.Name = renamed.Name;
        return true;
    }

    /// <summary>リストを並べ替える（ドラッグ＆ドロップ）。スマートリストは動かさない。</summary>
    /// <param name="nav">動かすリスト。</param>
    /// <param name="newIndex">移動先の位置（<see cref="Lists"/> の中での位置）。</param>
    public async Task MoveListAsync(NavItemViewModel nav, int newIndex)
    {
        ArgumentNullException.ThrowIfNull(nav);

        var oldIndex = Lists.IndexOf(nav);
        if (oldIndex < 0 || nav.List is null || Lists.Count == 0)
        {
            return;
        }

        newIndex = Math.Clamp(newIndex, 0, Lists.Count - 1);
        if (newIndex == oldIndex)
        {
            return;
        }

        Lists.Move(oldIndex, newIndex);
        List<Guid> order = [.. Lists.Select(n => n.List!.Id)];
        var changed = await taskService.ReorderListsAsync(nav.List.Id, order);
        foreach (var list in changed)
        {
            if (Lists.FirstOrDefault(n => n.ListId == list.Id)?.List is { } shown)
            {
                shown.SortKey = list.SortKey;
            }
        }

        if (!Lists.Select(n => n.List!.Id).SequenceEqual(order))
        {
            // 終わるのを待つ間に読み込み直して、並べ替える前の順に戻っている
            await ReloadListsAsync();
        }
    }

    /// <summary>
    /// 一覧でタスクを並べ替えたあとに呼ぶ（ドラッグ＆ドロップ。並べ替えは一覧の部品が <see cref="ActiveTasks"/> で済ませている）。
    /// 今の <see cref="ActiveTasks"/> の順番を保存する。
    /// </summary>
    public async Task SaveTaskOrderAsync(TaskItemViewModel task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (!CanReorderTasks || !ActiveTasks.Contains(task))
        {
            return;
        }

        var changed = await taskService.ReorderTasksAsync(task.Id, [.. ActiveTasks.Select(t => t.Id)]);
        foreach (var item in changed)
        {
            ActiveTasks.FirstOrDefault(t => t.Id == item.Id)?.Update(item, clock.Today);
        }
    }

    /// <summary>タスクの移動先にできるリスト（ユーザーのリストのうち、タスクが今入っているリスト以外）。</summary>
    public IReadOnlyList<NavItemViewModel> GetMoveTargets(TaskItemViewModel task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return [.. Lists.Where(n => n.ListId is { } id && id != task.Model.ListId)];
    }

    /// <summary>
    /// タスクを別のリストの末尾へ移す（ドラッグ＆ドロップか、右クリックのメニューから）。
    /// スマートリストや、今と同じリストには移さない。
    /// </summary>
    /// <returns>移したか。</returns>
    public async Task<bool> MoveTaskToListAsync(TaskItemViewModel task, NavItemViewModel target)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(target);
        if (target.ListId is not { } listId || listId == task.Model.ListId)
        {
            return false;
        }

        await taskService.MoveTaskToListAsync(task.Id, listId);

        // 表示中のリストから出たタスクは一覧から消える（詳細ペインも閉じる）。スマートリストではそのまま残る
        await ReloadTasksAsync();
        return true;
    }

    /// <summary>選んでいるリストを削除する。確認は呼び出す側（UI）で行う。既定のリストは削除できない。</summary>
    [RelayCommand]
    private async Task DeleteSelectedListAsync()
    {
        if (SelectedNavItem is not { List: { IsDefault: false } list } nav)
        {
            return;
        }

        // 終わるのを待つ間に、ほかのリストが選ばれることがある
        await taskService.DeleteListAsync(list.Id);
        Lists.Remove(nav);
        if (ReferenceEquals(SelectedNavItem, nav))
        {
            SelectedNavItem = SmartLists[0];
        }
    }

    /// <summary>タイトル・メモ・ステップを検索する。空なら検索をやめて元のリストに戻る。</summary>
    [RelayCommand]
    private async Task SearchAsync(string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            SearchKeyword = null;
            SelectedNavItem ??= SmartLists[0];
            await ReloadTasksAsync();
            return;
        }

        SearchKeyword = keyword.Trim();
        SelectedNavItem = null;
        SelectedTask = null;
        await ReloadTasksAsync();
    }

    /// <summary>追加欄で Enter を押したタスク。</summary>
    /// <param name="Order">Enter を押した順の番号（失敗して、もう一度追加するときも変えない）。</param>
    /// <param name="ListId">追加先のリスト。スマートリストで追加したときは null（既定のリストに入れる）。</param>
    private sealed record NewTask(int Order, Guid? ListId, string Title, bool AddToMyDay, bool IsImportant, DateOnly? DueDate);
}
