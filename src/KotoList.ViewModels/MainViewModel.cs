using System.Collections.ObjectModel;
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
    IClock clock) : ObservableObject
{
    private readonly TaskCompletionSource initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Guid defaultListId;
    private int loadVersion;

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

    /// <summary>
    /// チェックを入れたが、まだ完了済みに移していないタスクの ID。アプリを閉じるまで覚えておく
    /// （別のリストを開いて戻っても、その場に残す）。
    /// </summary>
    private readonly HashSet<Guid> pendingCompletedIds = [];

    /// <summary>今表示している一覧（リストやスマートリストのキー、検索のキーワード）。</summary>
    private string? shownViewKey;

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

    /// <summary>
    /// 起動時と、データを置き換えた（インポートした）あとに呼ぶ。
    /// 既定のリストを用意し、リストを読み込んで、設定の「起動時に表示するリスト」を表示する。
    /// </summary>
    /// <param name="defaultListName">既定のリストを作るときの名前（表示言語に合わせて UI 側で決める）。</param>
    public async Task InitializeAsync(string defaultListName)
    {
        var defaultList = await taskService.EnsureDefaultListAsync(defaultListName);
        defaultListId = defaultList.Id;

        Lists.Clear();
        foreach (var list in await lists.GetAllAsync())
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

    /// <summary>詳細ペインを閉じる。保存していないタイトルとメモは、保存し終わるまで待つ。</summary>
    public async Task CloseDetailAsync()
    {
        var detail = Detail;
        SelectedTask = null;
        if (detail?.SaveChangesCommand.ExecutionTask is { } saving)
        {
            await saving;
        }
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

        if (detail.SaveChangesCommand.ExecutionTask is { IsCompleted: false } saving)
        {
            await saving;
        }

        // 入力の途中でも呼ばれるので、表示している文字を変えない保存の仕方にする
        await detail.SaveTextForSyncAsync();
    }

    /// <summary>
    /// 同期で受け取った変更を、リストの一覧、タスクの一覧、詳細ペインに反映する（同期の形式 3.10）。
    /// 選んでいるリストが無くなったときは「今日の予定」にする。
    /// </summary>
    public async Task ReloadAfterSyncAsync()
    {
        var all = await lists.GetAllAsync();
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
            return;
        }

        // 詳細ペインのタスクを受け取ったか（ステップを変えても、タスクの更新日時が変わる）
        var detailUpdatedAt = Detail?.Item.Model.UpdatedAt;
        await ReloadTasksAsync();
        if (Detail is { } detail && detail.Item.Model.UpdatedAt != detailUpdatedAt)
        {
            detail.AcceptReceivedText();
            await detail.ReloadStepsAfterSyncAsync();
        }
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

        // 別の一覧を開いたので、読み込みが終わる前に戻ってきても、残しているタスクを戻さない
        shownViewKey = null;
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

        Detail = value is null ? null : new TaskDetailViewModel(value, taskService, steps, clock);

        // 前のタスクの、保存していないタイトルとメモを保存する
        if (previous is { HasUnsavedChanges: true })
        {
            previous.SaveChangesCommand.Execute(null);
        }

        Detail?.LoadStepsCommand.Execute(null);
    }

    /// <summary>表示中の一覧（リスト、スマートリスト、検索結果）を読み込み直す。</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ReloadTasksAsync()
    {
        var version = ++loadVersion;
        var today = clock.Today;

        // 同じ一覧を読み込み直すときは、その場に残しているタスクの位置を覚えておく。
        // スマートリスト（重要・計画済み・すべて）は完了したタスクを読み込まないので、あとで同じ位置に戻す
        var viewKey = SearchKeyword is { } searching ? "search:" + searching : SelectedNavItem?.Key;
        var keptPositions = viewKey == shownViewKey
            ? ActiveTasks
                .Select((t, index) => (Index: index, t.Id))
                .Where(p => pendingCompletedIds.Contains(p.Id))
                .ToList()
            : [];

        IReadOnlyList<TaskItem> loaded;
        if (SearchKeyword is { } keyword)
        {
            loaded = await items.SearchAsync(keyword);
        }
        else if (SelectedNavItem?.SmartList is { } kind)
        {
            loaded = await items.GetSmartListAsync(kind, today);
        }
        else if (SelectedNavItem?.ListId is { } listId)
        {
            loaded = await items.GetByListAsync(listId);
        }
        else
        {
            loaded = [];
        }

        // スマートリストの「完了済み」では、すべて完了済みの側に出す
        var keepPending = SelectedNavItem?.SmartList != SmartListKind.Completed || SearchKeyword is not null;
        List<(int Index, TaskItem Item)> restored = [];
        if (keepPending)
        {
            foreach (var (index, id) in keptPositions.Where(p => loaded.All(item => item.Id != p.Id)))
            {
                // 一覧の条件から外れたタスク（重要の印を外した、期限を消したなど）は戻さない
                if (await items.GetAsync(id) is { IsCompleted: true, IsDeleted: false } item && BelongsToShownView(item, today))
                {
                    restored.Add((index, item));
                }
            }
        }

        // 読み込み中に別のリストが選ばれたら、古い結果は捨てる
        if (version != loadVersion)
        {
            return;
        }

        shownViewKey = viewKey;

        var selectedId = SelectedTask?.Id;
        ActiveTasks.Clear();
        CompletedTasks.Clear();
        var pending = restored.Count;
        foreach (var item in loaded)
        {
            var stays = item.IsCompleted && keepPending && pendingCompletedIds.Contains(item.Id);
            pending += stays ? 1 : 0;
            (item.IsCompleted && !stays ? CompletedTasks : ActiveTasks).Add(new TaskItemViewModel(item, today));
        }

        foreach (var (index, item) in restored)
        {
            ActiveTasks.Insert(Math.Min(index, ActiveTasks.Count), new TaskItemViewModel(item, today));
        }

        CompletedCount = CompletedTasks.Count;
        PendingCompletedCount = pending;
        SelectedTask = selectedId is null
            ? null
            : ActiveTasks.Concat(CompletedTasks).FirstOrDefault(t => t.Id == selectedId);
    }

    /// <summary>完了したかどうかを除いて、表示している一覧（リストかスマートリスト）に入るタスクか。</summary>
    private bool BelongsToShownView(TaskItem item, DateOnly today) => SelectedNavItem switch
    {
        { SmartList: { } kind } => SmartListRules.MatchesIgnoringCompletion(kind, today, item),
        { ListId: { } listId } => item.ListId == listId,
        _ => false,
    };

    /// <summary>検索を始めた・やめたときは、別の一覧として扱う。</summary>
    partial void OnSearchKeywordChanged(string? value) => shownViewKey = null;

    /// <summary>タスクを追加したとき（画面で、追加したタスクまでスクロールするため）。</summary>
    public event EventHandler<TaskItemViewModel>? TaskAdded;

    [RelayCommand(CanExecute = nameof(CanExecuteAddTask))]
    private async Task AddTaskAsync()
    {
        var nav = SelectedNavItem;
        var title = NewTaskTitle.Trim();
        if (nav is null || title.Length == 0)
        {
            return;
        }

        // スマートリストで追加したタスクは既定のリストに入れ、そのスマートリストに出るようにする
        var item = await taskService.AddTaskAsync(
            nav.ListId ?? defaultListId,
            title,
            addToMyDay: nav.SmartList == SmartListKind.MyDay,
            isImportant: nav.SmartList == SmartListKind.Important,
            dueDate: nav.SmartList == SmartListKind.Planned ? clock.Today : null);

        NewTaskTitle = "";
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

        var added = new TaskItemViewModel(item, clock.Today);
        ActiveTasks.Add(added);
        TaskAdded?.Invoke(this, added);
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

        // 繰り返しのタスクは、次の回をその場所に作るので、すぐに完了済みに移す
        if (completed && task.Model.Recurrence is null && !settings.MoveCompletedTasksImmediately)
        {
            pendingCompletedIds.Add(task.Id);
        }
        else
        {
            pendingCompletedIds.Remove(task.Id);
        }

        await taskService.SetCompletedAsync(task.Id, completed);
        await ReloadTasksAsync();
    }

    /// <summary>
    /// 「完了したタスクを片付ける」。チェックを入れてその場に残しているタスクを、すべて完了済みに移す。
    /// </summary>
    [RelayCommand]
    private async Task MovePendingCompletedTasksAsync()
    {
        pendingCompletedIds.Clear();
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
        var nav = NavItemViewModel.ForList(list);
        Lists.Add(nav);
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
        var changed = await taskService.ReorderListsAsync(nav.List.Id, [.. Lists.Select(n => n.List!.Id)]);
        foreach (var list in changed)
        {
            if (Lists.FirstOrDefault(n => n.ListId == list.Id)?.List is { } shown)
            {
                shown.SortKey = list.SortKey;
            }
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
        if (SelectedNavItem?.List is not { IsDefault: false } list)
        {
            return;
        }

        await taskService.DeleteListAsync(list.Id);
        Lists.Remove(SelectedNavItem);
        SelectedNavItem = SmartLists[0];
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
}
