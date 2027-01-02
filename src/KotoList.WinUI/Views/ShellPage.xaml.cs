using System.ComponentModel;
using System.Globalization;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Import.MsTodo;
using KotoList.ViewModels;
using KotoList.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace KotoList.WinUI.Views;

/// <summary>
/// メイン画面（ナビゲーション、タスク一覧、詳細ペイン。設計書 8 章）。
/// </summary>
public sealed partial class ShellPage : Page
{
    private static readonly ResourceLoader Strings = new();

    private bool rebuildingNav;

    /// <summary>true の間は、表示するリストが変わっても設定画面を閉じない（インポートのあとの読み込み直し）。</summary>
    private bool keepSettingsOpen;

    // 詳細ペインに表示しているタスク（期限などの文字を更新するため、変更を受け取る）
    private TaskDetailViewModel? observedDetail;

    private bool updatingDueCalendar;

    /// <summary>ドラッグを始めるまでに、ポインターを動かす距離（Windows の既定のドラッグの距離と同じ 4 px）。</summary>
    private const double DragThreshold = 4;

    /// <summary>ドラッグしているリスト（左のリストの並べ替え）。</summary>
    private NavItemViewModel? draggingList;

    /// <summary>ドラッグしているタスク（左のリストへの移動と、一覧の中での並べ替え）。</summary>
    private TaskItemViewModel? draggingTask;

    /// <summary>ドラッグしたタスクを左のリストに落としたか（このときは、一覧の中での並べ替えとして保存しない）。</summary>
    private bool taskDroppedOnList;

    /// <summary>左ボタンを押しているリストと、押した位置（ここから動かしたらドラッグを始める）。</summary>
    private NavItemViewModel? pressedList;

    private Point pressedPosition;

    /// <summary>詳細ペインの幅（ShellPage.xaml の OpenPaneLength）。</summary>
    private const double DetailPaneWidth = 360;

    private readonly ILogger<ShellPage> logger = App.Services.GetRequiredService<ILogger<ShellPage>>();

    /// <summary>操作の失敗の知らせ（ダイアログを開いている間の失敗は、閉じたあとに知らせる）。</summary>
    private readonly OperationErrorNotifier operationErrors;

    /// <summary>MCP サーバーがデータを変えたという知らせ。アプリが終わるまで待ち続ける。</summary>
    private EventWaitHandle? externalChange;

    private RegisteredWaitHandle? externalChangeWait;

    public ShellPage()
    {
        ViewModel = App.Services.GetRequiredService<MainViewModel>();
        operationErrors = new OperationErrorNotifier(ShowOperationErrorDialogAsync);
        InitializeComponent();

        ViewModel.Lists.CollectionChanged += (_, _) => RebuildNavItems();
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        ViewModel.TaskAdded += (_, task) => ActiveList.ScrollIntoView(task);
        Loaded += ShellPage_Loaded;
    }

    public MainViewModel ViewModel { get; }

    /// <summary>
    /// データを置き換えた（インポートした）あとに、リストと一覧を読み込み直す。設定画面を開いていたら、開いたままにする。
    /// </summary>
    public async Task ReloadAllAsync()
    {
        keepSettingsOpen = true;
        try
        {
            await ViewModel.InitializeAsync(Strings.GetString("DefaultListName"));
        }
        finally
        {
            keepSettingsOpen = false;
        }

        RebuildNavItems();
        if (IsSettingsOpen)
        {
            SettingsPanel.ViewModel.LoadStartupChoices(ViewModel.SmartLists.Concat(ViewModel.Lists));
        }
    }

    /// <summary>
    /// 操作に失敗したことを知らせる。画面が実際のデータと合わなくなっていることがあるので、先に一覧を読み直す。
    /// </summary>
    /// <param name="kind">失敗の種類。</param>
    /// <param name="keepsInput">入力が残っていて、もう一度保存する失敗か（ほかの失敗を知らせている途中なら、知らせない）。</param>
    public Task ShowOperationErrorAsync(OperationErrorKind kind, bool keepsInput = false) =>
        operationErrors.NotifyAsync(kind, keepsInput);

    private async Task ShowOperationErrorDialogAsync(OperationErrorKind kind)
    {
        try
        {
            try
            {
                // 起動したときの読み込みに失敗していたら、初めから読み込む
                await (ViewModel.SelectedNavItem is null && !ViewModel.IsSearching
                    ? ReloadAllAsync()
                    : ReloadChangedDataAsync(ViewModel.ReloadAfterExternalChangeAsync));
            }
            catch (Exception ex)
            {
                // 読み直しもできないとき（ディスクのエラーなど）も、知らせることはする
                LogReloadFailed(logger, ex);
            }

            var message = Strings.GetString($"OperationError_{kind}") + DescribeUnsavedInput();

            await DialogQueue.ShowAsync(new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = MainWindow.DialogTheme(XamlRoot),
                Title = Strings.GetString("OperationError_Title"),
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                CloseButtonText = Strings.GetString("Dialog_OK"),
                DefaultButton = ContentDialogButton.Close,
            });
        }
        catch (Exception ex)
        {
            // ダイアログを出せないときは、記録だけにする
            LogReloadFailed(logger, ex);
        }
    }

    /// <summary>
    /// 閉じたタスクに保存できていない入力が残っていることと、追加できていないタスクがあることを知らせる文（前の文に続けて出す）。無ければ空。
    /// </summary>
    public string DescribeUnsavedInput()
    {
        return Describe("OperationError_UnsavedInputFormat", ViewModel.UnsavedInputTitles)
            + Describe("OperationError_UnaddedTasksFormat", ViewModel.UnaddedTaskTitles);

        static string Describe(string key, IReadOnlyList<string> titles) =>
            titles.Count == 0 ? "" : "\n\n" + Format(key, string.Join("\n", titles));
    }

    /// <summary>入力のほかに、完了できなかった操作があることを知らせる文（前の文に続けて出す）。無ければ空。</summary>
    public static string DescribeFailedOperation(OperationErrorKind? kind) =>
        kind is null ? "" : "\n\n" + Strings.GetString("OperationError_FailedOperation");

    /// <summary>入力を保存できなかったことを知らせ、保存せずに閉じるかを選んでもらう。</summary>
    /// <param name="kind">保存できなかった理由。分からなければ null。</param>
    /// <param name="failedOperation">入力のほかに、完了できなかった操作の失敗の種類。無ければ null。</param>
    /// <returns>保存せずに閉じるか。</returns>
    public async Task<bool> ConfirmCloseWithoutSavingAsync(OperationErrorKind? kind, OperationErrorKind? failedOperation)
    {
        var reason = kind is null ? "" : Strings.GetString($"OperationError_{kind}") + "\n\n";
        var message = reason + Format("CloseUnsaved_MessageFormat", string.Join("\n", ViewModel.TitlesToSaveBeforeExit))
            + DescribeFailedOperation(failedOperation);
        var result = await DialogQueue.ShowAsync(new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = MainWindow.DialogTheme(XamlRoot),
            Title = Strings.GetString("CloseUnsaved_Title"),
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = Strings.GetString("CloseUnsaved_Close"),
            CloseButtonText = Strings.GetString("CloseUnsaved_Stay"),
            DefaultButton = ContentDialogButton.Close,
        });
        return result == ContentDialogResult.Primary;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "操作に失敗したあとの読み直しか、知らせるダイアログに失敗しました")]
    private static partial void LogReloadFailed(ILogger logger, Exception exception);

    /// <summary>タスクを開く（通知から開いたとき）。設定画面を開いていたら閉じる。</summary>
    public async Task ShowTaskAsync(Guid taskId)
    {
        ShowSettings(false);
        await ViewModel.ShowTaskAsync(taskId);
    }

    // ---- x:Bind で使う関数 ----

    public static string GetHeader(NavItemViewModel? nav, string? searchKeyword) =>
        searchKeyword is not null ? Format("SearchHeaderFormat", searchKeyword)
        : nav is null ? ""
        : NavItemName(nav.SmartList, nav.Name);

    /// <summary>ナビゲーションの項目の表示名（スマートリストは表示言語に合わせた名前、ユーザーのリストはリスト名）。</summary>
    public static string NavItemName(SmartListKind? smartList, string name) =>
        smartList is { } kind ? SmartListName(kind) : name;

    public static string CompletedHeader(int count) => Format("CompletedHeaderFormat", count);

    public static Visibility VisibleIfPositive(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public static string StarGlyph(bool important) => important ? "" : "";

    public static string ImportantLabel(bool important) => Strings.GetString(important ? "Important_Unmark" : "Important_Mark");

    public static string MyDayLabel(bool inMyDay) => Strings.GetString(inMyDay ? "MyDay_Remove" : "MyDay_Add");

    public static string StoredTextLabel(string? text) =>
        Format("UnsavedInput_StoredFormat", string.IsNullOrWhiteSpace(text) ? Strings.GetString("UnsavedInput_StoredEmpty") : text);

    public static double CompletedOpacity(bool completed) => completed ? 0.6 : 1.0;

    public static string DueDateText(DateOnly? dueDate) =>
        dueDate is { } date ? Format("DueDate_Format", DateLabel(date)) : Strings.GetString("DueDate_Add");

    public static string ReminderText(DateTimeOffset? reminderAt)
    {
        if (reminderAt is not { } at)
        {
            return Strings.GetString("Reminder_Add");
        }

        var local = at.ToLocalTime();
        return Format("Reminder_Format", DateLabel(DateOnly.FromDateTime(local.DateTime)), local.ToString("t", DisplayCulture));
    }

    public static string RecurrenceText(RecurrenceRule? rule) =>
        rule is null ? Strings.GetString("Repeat_Add") : Format("Repeat_Format", DescribeRecurrence(rule));

    // ---- 初期化とナビゲーション ----

    private async void ShellPage_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= ShellPage_Loaded;

        // 読み込んでいる間に MCP サーバーが変えたことも受け取れるよう、読み込む前に作る
        externalChange = ExternalChangeSignal.Create();
        try
        {
            await ViewModel.InitializeAsync(Strings.GetString("DefaultListName"));
        }
        catch (Exception ex) when (App.TryHandleOperationError(ex))
        {
            // 知らせるときに読み込み直す。同期などのきっかけは、このまま用意する
        }

        RebuildNavItems();
        ImportSuggestionBar.IsOpen = IsMsTodoImportEnabled && Settings.ShowImportSuggestion;

        // 同期（同期の形式 3.10、4 章）：同期の前に詳細ペインの編集中の内容を保存し、受け取ったら読み込み直す
        var sync = Sync;
        sync.BeforeSync = ViewModel.SaveDetailChangesAsync;
        sync.AfterDataReceived = () => ReloadChangedDataAsync(ViewModel.ReloadAfterSyncAsync);
        sync.AfterExternalChange = () => ReloadChangedDataAsync(ViewModel.ReloadAfterExternalChangeAsync);
        externalChangeWait = ExternalChangeSignal.Listen(
            externalChange, () => DispatcherQueue.TryEnqueue(async () => await sync.OnExternalDataChangedAsync()));
        await sync.OnLaunchedAsync();
    }

    /// <summary>同期のきっかけ（アプリに 1 つだけのもの）。</summary>
    private static SyncViewModel Sync => App.Services.GetRequiredService<SyncViewModel>();

    /// <summary>
    /// 同期や MCP サーバーによる変更を、リストと一覧と詳細ペインに反映する。設定画面を開いていたら、開いたままにする。
    /// </summary>
    private async Task ReloadChangedDataAsync(Func<Task> reload)
    {
        keepSettingsOpen = true;
        try
        {
            await reload();
        }
        finally
        {
            keepSettingsOpen = false;
        }

        RebuildNavItems();
        UpdateHeader();
        if (IsSettingsOpen)
        {
            SettingsPanel.ViewModel.LoadStartupChoices(ViewModel.SmartLists.Concat(ViewModel.Lists));
        }
    }

    /// <summary>
    /// 日付が変わっていたら、一覧を読み込み直す。詳細ペインの「今日」「明日」の文字も、今の日付に合わせる。
    /// </summary>
    public async Task RefreshIfDayChangedAsync()
    {
        // ドラッグしている間は一覧を変えない（次の間隔でまた確かめる）
        if (draggingTask is not null)
        {
            return;
        }

        await ViewModel.RefreshIfDayChangedAsync();

        // 期限の値が同じだと変更の知らせが来ないので、ここで文字を作り直す（日付が変わっていなければ同じ文字になる）
        UpdateDetailLabels();
    }

    // ---- To Do からの取り込み（設計書 9 章） ----

    /// <summary>To Do からの取り込みを使えるか（To Do の提供終了後に外すための機能フラグ）。</summary>
    public static bool IsMsTodoImportEnabled => App.Services.GetRequiredService<MsTodoImportSettings>().IsEnabled;

    private static IAppSettings Settings => App.Services.GetRequiredService<IAppSettings>();

    /// <summary>To Do からの取り込みのダイアログを出す。取り込んだら、リストと一覧を読み込み直す。</summary>
    public async Task ShowMsTodoImportAsync()
    {
        // 取り込む前に同期を済ませ、重複の確かめを同期したデータで行う（同期の形式 3.7）
        await Sync.SyncInBackgroundAsync();

        var dialog = new MsTodoImportDialog { XamlRoot = XamlRoot, RequestedTheme = MainWindow.DialogTheme(XamlRoot) };
        await DialogQueue.ShowAsync(dialog);

        if (dialog.ViewModel.HasImported)
        {
            Settings.ShowImportSuggestion = false;
            ImportSuggestionBar.IsOpen = false;
            await ReloadAllAsync();

            // 取り込みは TaskService を通らないので、変えたことを知らせる代わりにここで同期する
            await Sync.SyncInBackgroundAsync();
        }
    }

    private async void ImportSuggestionButton_Click(object sender, RoutedEventArgs e) => await ShowMsTodoImportAsync();

    private void ImportSuggestionBar_CloseButtonClick(InfoBar sender, object args) => Settings.ShowImportSuggestion = false;

    /// <summary>ナビゲーションの項目を作り直す（スマートリスト、区切り線、ユーザーのリスト）。</summary>
    private void RebuildNavItems()
    {
        rebuildingNav = true;
        try
        {
            NavView.MenuItems.Clear();
            foreach (var nav in ViewModel.SmartLists)
            {
                NavView.MenuItems.Add(CreateNavItem(nav, SmartListName(nav.SmartList!.Value), SmartListGlyph(nav.SmartList.Value)));
            }

            NavView.MenuItems.Add(new NavigationViewItemSeparator());

            foreach (var nav in ViewModel.Lists)
            {
                var item = CreateNavItem(nav, nav.Name, "");

                // 右クリックのメニュー: 名前の変更（すべてのリスト）と削除（既定のリスト以外）
                var rename = new MenuFlyoutItem
                {
                    Text = Strings.GetString("RenameListMenuItem"),
                    Icon = new SymbolIcon(Symbol.Rename),
                    KeyboardAcceleratorTextOverride = "F2",
                };
                rename.Click += async (_, _) => await ShowRenameListDialogAsync(nav);
                var menu = new MenuFlyout { Items = { rename } };
                if (nav.List is { IsDefault: false })
                {
                    var delete = new MenuFlyoutItem { Text = Strings.GetString("DeleteListMenuItem"), Icon = new SymbolIcon(Symbol.Delete) };
                    delete.Click += async (_, _) => await ConfirmDeleteListAsync(nav);
                    menu.Items.Add(delete);
                }

                item.ContextFlyout = menu;

                // ドラッグ＆ドロップで並べ替える。ほかのリストの上に落とすと、そのリストの位置に入る。
                // NavigationViewItem は押したときにポインターを捕まえるため、CanDrag ではドラッグが始まらない。
                // 押してから動かしたときに、コードでドラッグを始める（処理済みのイベントも受け取る）
                item.AllowDrop = true;
                item.AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
                {
                    var point = e.GetCurrentPoint(item);
                    pressedList = point.Properties.IsLeftButtonPressed ? nav : null;
                    pressedPosition = point.Position;
                }), handledEventsToo: true);
                item.AddHandler(PointerMovedEvent, new PointerEventHandler(async (_, e) =>
                {
                    if (!ReferenceEquals(pressedList, nav))
                    {
                        return;
                    }

                    var point = e.GetCurrentPoint(item);
                    if (!point.Properties.IsLeftButtonPressed)
                    {
                        pressedList = null;
                        return;
                    }

                    if (Math.Abs(point.Position.X - pressedPosition.X) < DragThreshold
                        && Math.Abs(point.Position.Y - pressedPosition.Y) < DragThreshold)
                    {
                        return;
                    }

                    pressedList = null;
                    await item.StartDragAsync(point);
                }), handledEventsToo: true);
                item.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => pressedList = null), handledEventsToo: true);
                item.DragStarting += (_, e) =>
                {
                    draggingList = nav;
                    e.Data.RequestedOperation = DataPackageOperation.Move;
                };
                item.DropCompleted += (_, _) => draggingList = null;
                item.DragOver += (_, e) =>
                {
                    if (draggingList is not null && !ReferenceEquals(draggingList, nav))
                    {
                        e.AcceptedOperation = DataPackageOperation.Move;
                    }
                    else if (draggingTask is { } task && nav.ListId is { } listId && listId != task.Model.ListId)
                    {
                        // タスクを別のリストへ移す
                        e.AcceptedOperation = DataPackageOperation.Move;
                        e.DragUIOverride.Caption = Format("DragCaption_MoveToListFormat", nav.Name);
                    }
                };
                item.Drop += (_, e) =>
                {
                    if (draggingTask is { } task)
                    {
                        draggingTask = null;
                        taskDroppedOnList = true;
                        e.Handled = true;

                        // 一覧を読み込み直すので、ドラッグの処理が終わってから行う
                        DispatcherQueue.TryEnqueue(async () => await ViewModel.MoveTaskToListAsync(task, nav));
                        return;
                    }

                    var dragged = draggingList;
                    draggingList = null;
                    if (dragged is not null && !ReferenceEquals(dragged, nav))
                    {
                        e.Handled = true;

                        // 並べ替えるとナビゲーションの項目を作り直すので、この項目のイベントが終わってから行う
                        DispatcherQueue.TryEnqueue(async () => await ViewModel.MoveListAsync(dragged, ViewModel.Lists.IndexOf(nav)));
                    }
                };

                // F2: リストの名前を変える（エクスプローラーと同じキー）
                item.KeyDown += async (_, e) =>
                {
                    if (e.Key == VirtualKey.F2)
                    {
                        e.Handled = true;
                        await ShowRenameListDialogAsync(nav);
                    }
                };

                NavView.MenuItems.Add(item);
            }

            SyncNavSelection();
        }
        finally
        {
            rebuildingNav = false;
        }
    }

    private static NavigationViewItem CreateNavItem(NavItemViewModel nav, string name, string glyph) => new()
    {
        Content = name,
        Tag = nav,
        Icon = new FontIcon { Glyph = glyph },
    };

    /// <summary>設定画面とタスク一覧を切り替える。</summary>
    private void ShowSettings(bool show)
    {
        if (show == IsSettingsOpen)
        {
            return;
        }

        if (show)
        {
            // リストが増減していることがあるので、開くたびに選択肢を入れ直す
            SettingsPanel.ViewModel.LoadStartupChoices(ViewModel.SmartLists.Concat(ViewModel.Lists));

            // OneDrive や iCloud for Windows を入れたあとなど、同期フォルダーの場所が変わっていることがあるので、開くたびに読み直す
            SettingsPanel.RefreshSync();

            // ストアで購入したり、返金されたりしていることがあるので、開くたびに確かめ直す
            SettingsPanel.RefreshAiTools();
        }

        SettingsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        DetailSplitView.Visibility = show ? Visibility.Collapsed : Visibility.Visible;

        if (!show)
        {
            rebuildingNav = true;
            try
            {
                SyncNavSelection();
            }
            finally
            {
                rebuildingNav = false;
            }
        }
    }

    private bool IsSettingsOpen => SettingsPanel.Visibility == Visibility.Visible;

    private void SyncNavSelection()
    {
        if (IsSettingsOpen)
        {
            NavView.SelectedItem = NavView.SettingsItem;
            return;
        }

        NavView.SelectedItem = NavView.MenuItems
            .OfType<NavigationViewItem>()
            .FirstOrDefault(i => ReferenceEquals(i.Tag, ViewModel.SelectedNavItem));
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (rebuildingNav)
        {
            return;
        }

        if (args.IsSettingsSelected)
        {
            ShowSettings(true);
            return;
        }

        if (args.SelectedItemContainer?.Tag is NavItemViewModel nav)
        {
            // 設定画面から、設定を開く前と同じリストに戻ったときは SelectedNavItem が変わらないので、ここで戻す
            ShowSettings(false);
            ViewModel.SelectedNavItem = nav;
        }
    }

    private async void NavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer?.Tag is "NewList")
        {
            await ShowNewListDialogAsync();
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.SelectedNavItem):
                // リストの作成や検索で表示するリストが変わったら、設定画面を閉じる
                if (!keepSettingsOpen)
                {
                    ShowSettings(false);
                }

                rebuildingNav = true;
                try
                {
                    SyncNavSelection();
                }
                finally
                {
                    rebuildingNav = false;
                }

                // 完了済みのスマートリストでは、完了済みを最初から開いておく
                CompletedExpander.IsExpanded = ViewModel.SelectedNavItem?.SmartList == SmartListKind.Completed;
                UpdateHeader();
                break;

            case nameof(MainViewModel.SearchKeyword):
                UpdateHeader();
                break;

            case nameof(MainViewModel.SelectedTask):
                SyncTaskSelection();
                break;

            case nameof(MainViewModel.Detail):
                ObserveDetail();
                break;
        }
    }

    /// <summary>一覧の見出し（リスト名か検索結果）を設定する。</summary>
    private void UpdateHeader() => HeaderText.Text = GetHeader(ViewModel.SelectedNavItem, ViewModel.SearchKeyword);

    // ---- 詳細ペインの期限、リマインダー、繰り返しの文字 ----

    /// <summary>詳細ペインに表示しているタスクの変更を受け取る（文字を更新するため）。</summary>
    private void ObserveDetail()
    {
        if (observedDetail is not null)
        {
            observedDetail.PropertyChanged -= Detail_PropertyChanged;
        }

        observedDetail = ViewModel.Detail;
        if (observedDetail is not null)
        {
            observedDetail.PropertyChanged += Detail_PropertyChanged;
        }

        UpdateDetailLabels();
    }

    private void Detail_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TaskDetailViewModel.DueDate) or nameof(TaskDetailViewModel.ReminderAt)
            or nameof(TaskDetailViewModel.Recurrence) or null or "")
        {
            UpdateDetailLabels();
        }
    }

    /// <summary>
    /// 期限、リマインダー、繰り返しのボタンの文字と読み上げ用の名前を設定する。
    /// 「無い」ときも「期限を追加」などの文言を出すが、x:Bind の関数は引数が null だと呼ばれず FallbackValue になるので、ここで設定する。
    /// </summary>
    private void UpdateDetailLabels()
    {
        var detail = ViewModel.Detail;
        SetButtonLabel(DueDateButton, DueDateLabel, detail is null ? "" : DueDateText(detail.DueDate));
        SetButtonLabel(ReminderButton, ReminderLabel, detail is null ? "" : ReminderText(detail.ReminderAt));
        SetButtonLabel(RecurrenceButton, RecurrenceLabel, detail is null ? "" : RecurrenceText(detail.Recurrence));
    }

    private static void SetButtonLabel(Button button, TextBlock label, string text)
    {
        label.Text = text;
        AutomationProperties.SetName(button, text);
    }

    // ---- タスク一覧 ----

    /// <summary>
    /// 一覧の選択を <see cref="MainViewModel.SelectedTask"/> に合わせる
    /// （選択を外したときや、一覧を読み込み直して項目が新しくなったとき）。
    /// </summary>
    private void SyncTaskSelection()
    {
        var task = ViewModel.SelectedTask;
        ActiveList.SelectedItem = task is not null && ViewModel.ActiveTasks.Contains(task) ? task : null;
        CompletedList.SelectedItem = task is not null && ViewModel.CompletedTasks.Contains(task) ? task : null;
    }

    private void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListView list || list.SelectedItem is not TaskItemViewModel task)
        {
            return;
        }

        // 未完了と完了済みの一覧で、選択は 1 つだけにする
        var other = ReferenceEquals(list, ActiveList) ? CompletedList : ActiveList;
        other.SelectedItem = null;
        ViewModel.SelectedTask = task;
    }

    private void TaskList_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        draggingTask = e.Items.FirstOrDefault() as TaskItemViewModel;
        taskDroppedOnList = false;
        e.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private async void TaskList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        var droppedOnList = taskDroppedOnList;
        draggingTask = null;
        taskDroppedOnList = false;

        // 一覧の中で並べ替えたら、その順番を保存する（左のリストに落としたときは、移動として処理済み）
        if (!droppedOnList && ReferenceEquals(sender, ActiveList)
            && args.DropResult == DataPackageOperation.Move && args.Items.FirstOrDefault() is TaskItemViewModel task)
        {
            await ViewModel.SaveTaskOrderAsync(task);
            SyncTaskSelection();
        }
    }

    /// <summary>タスクの右クリックのメニュー（キーボードのメニュー キーや Shift+F10 でも開く）。</summary>
    private void TaskList_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if ((args.OriginalSource as FrameworkElement)?.DataContext is not TaskItemViewModel task
            || args.OriginalSource is not FrameworkElement target)
        {
            return;
        }

        args.Handled = true;

        // リストへ移動（移動先は、今入っているリスト以外のユーザーのリスト）
        var moveTo = new MenuFlyoutSubItem { Text = Strings.GetString("TaskMenu_MoveTo"), Icon = new SymbolIcon(Symbol.MoveToFolder) };
        foreach (var nav in ViewModel.GetMoveTargets(task))
        {
            var item = new MenuFlyoutItem { Text = nav.Name };
            item.Click += async (_, _) => await ViewModel.MoveTaskToListAsync(task, nav);
            moveTo.Items.Add(item);
        }

        moveTo.IsEnabled = moveTo.Items.Count > 0;

        var menu = new MenuFlyout { Items = { moveTo } };
        if (args.TryGetPosition(target, out var position))
        {
            menu.ShowAt(target, new FlyoutShowOptions { Position = position });
        }
        else
        {
            menu.ShowAt(target);
        }
    }

    private async void CompleteCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskItemViewModel task)
        {
            await ViewModel.ToggleCompletedCommand.ExecuteAsync(task);
        }
    }

    private async void ImportantButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskItemViewModel task)
        {
            await ViewModel.ToggleImportantCommand.ExecuteAsync(task);
        }
    }

    private async void NewTaskBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await ViewModel.AddTaskCommand.ExecuteAsync(null);
        }
    }

    private async void TaskList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        // Delete: 選択中のタスクを削除する（確認あり）。入力欄での Delete と区別するため、一覧にフォーカスがあるときだけ
        if (e.Key == VirtualKey.Delete && ViewModel.SelectedTask is { } task)
        {
            e.Handled = true;
            await ConfirmDeleteTaskAsync(task);
        }
    }

    private void FocusNewTask_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ShowSettings(false);
        NewTaskBox.Focus(FocusState.Keyboard);
        args.Handled = true;
    }

    private async void ToggleCompleted_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsSettingsOpen || ViewModel.SelectedTask is not { } task)
        {
            return;
        }

        args.Handled = true;
        await ViewModel.ToggleCompletedCommand.ExecuteAsync(task);
    }

    private async void ToggleMyDay_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsSettingsOpen || ViewModel.SelectedTask is not { } task)
        {
            return;
        }

        args.Handled = true;
        await ViewModel.ToggleMyDayCommand.ExecuteAsync(task);
    }

    private async void NewList_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ShowNewListDialogAsync();
    }

    // ---- 詳細ペイン ----

    /// <summary>
    /// ウィンドウが狭いときは、詳細ペインを表示できる幅まで縮める。SplitView は、ペインのほうが広いと、
    /// ペインを閉じていても中身をペインの幅に広げるので、縮めないと一覧の右端も切れる。
    /// </summary>
    private void ContentGrid_SizeChanged(object sender, SizeChangedEventArgs e) =>
        DetailSplitView.OpenPaneLength = Math.Min(DetailPaneWidth, e.NewSize.Width);

    private async void UseInputButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Detail is { } detail)
        {
            await detail.UseInputCommand.ExecuteAsync(null);
        }
    }

    private void UseStoredButton_Click(object sender, RoutedEventArgs e) => ViewModel.Detail?.UseStoredCommand.Execute(null);

    private void CloseDetailButton_Click(object sender, RoutedEventArgs e) => ViewModel.SelectedTask = null;

    private async void DetailCompleteCheckBox_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.ToggleCompletedCommand.ExecuteAsync(ViewModel.SelectedTask);

    private async void DetailImportantButton_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.ToggleImportantCommand.ExecuteAsync(ViewModel.SelectedTask);

    private async void DetailTitleBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ViewModel.Detail is { } detail)
        {
            e.Handled = true;
            await detail.SaveTitleCommand.ExecuteAsync(null);
        }
    }

    private async void DetailTitleBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!operationErrors.IsShowing && ViewModel.Detail is { } detail)
        {
            await detail.SaveTitleCommand.ExecuteAsync(null);
        }
    }

    private async void NoteBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!operationErrors.IsShowing && ViewModel.Detail is { } detail)
        {
            await detail.SaveNoteCommand.ExecuteAsync(null);
        }
    }

    private async void MyDayButton_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.ToggleMyDayCommand.ExecuteAsync(ViewModel.SelectedTask);

    // ステップ

    private async void NewStepBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ViewModel.Detail is { } detail)
        {
            e.Handled = true;
            await detail.AddStepCommand.ExecuteAsync(null);
        }
    }

    private async void StepCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskStepViewModel step && ViewModel.Detail is { } detail)
        {
            await detail.ToggleStepCompletedCommand.ExecuteAsync(step);
        }
    }

    private async void StepTitleBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await SaveStepTitleAsync(sender);
        }
    }

    private async void StepTitleBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!operationErrors.IsShowing)
        {
            await SaveStepTitleAsync(sender);
        }
    }

    private async Task SaveStepTitleAsync(object sender)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskStepViewModel step && ViewModel.Detail is { } detail)
        {
            await detail.SaveStepTitleCommand.ExecuteAsync(step);
        }
    }

    private async void DeleteStepButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskStepViewModel step && ViewModel.Detail is { } detail)
        {
            await detail.DeleteStepCommand.ExecuteAsync(step);
        }
    }

    // 期限

    private void DueDateFlyout_Opening(object sender, object e)
    {
        // 今の期限をカレンダーで選んだ状態にする。ここでの変更は期限の設定として扱わない
        updatingDueCalendar = true;
        try
        {
            DueCalendar.SelectedDates.Clear();
            if (ViewModel.Detail?.DueDate is { } due)
            {
                var date = ToDateTimeOffset(due);
                DueCalendar.SelectedDates.Add(date);
                DueCalendar.SetDisplayDate(date);
            }
            else
            {
                DueCalendar.SetDisplayDate(ToDateTimeOffset(Today));
            }
        }
        finally
        {
            updatingDueCalendar = false;
        }
    }

    private async void DueCalendar_SelectedDatesChanged(CalendarView sender, CalendarViewSelectedDatesChangedEventArgs args)
    {
        if (updatingDueCalendar || args.AddedDates.Count == 0)
        {
            return;
        }

        await SetDueDateAsync(DateOnly.FromDateTime(args.AddedDates[0].DateTime));
    }

    private async void DueTodayButton_Click(object sender, RoutedEventArgs e) => await SetDueDateAsync(Today);

    private async void DueTomorrowButton_Click(object sender, RoutedEventArgs e) => await SetDueDateAsync(Today.AddDays(1));

    private async void DueNextWeekButton_Click(object sender, RoutedEventArgs e)
    {
        // 来週の月曜日
        var days = ((int)DayOfWeek.Monday - (int)Today.DayOfWeek + 7) % 7;
        await SetDueDateAsync(Today.AddDays(days == 0 ? 7 : days));
    }

    private async void RemoveDueDateButton_Click(object sender, RoutedEventArgs e) => await SetDueDateAsync(null);

    private async Task SetDueDateAsync(DateOnly? dueDate)
    {
        DueDateFlyout.Hide();
        if (ViewModel.Detail is { } detail)
        {
            await detail.SetDueDateCommand.ExecuteAsync(dueDate);
        }
    }

    // リマインダー

    private void ReminderFlyout_Opening(object sender, object e)
    {
        // 今のリマインダー。無ければ、次のちょうどの時刻（例: 14:20 なら 15:00）
        var now = DateTimeOffset.Now;
        var initial = ViewModel.Detail?.ReminderAt?.ToLocalTime()
            ?? new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, now.Offset).AddHours(1);
        ReminderDatePicker.Date = initial.Date;
        ReminderTimePicker.SelectedTime = initial.TimeOfDay;
    }

    private async void SetReminderButton_Click(object sender, RoutedEventArgs e)
    {
        if (ReminderDatePicker.Date is not { } date || ReminderTimePicker.SelectedTime is not { } time)
        {
            return;
        }

        var local = date.Date + time;
        var reminderAt = new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
        ReminderFlyout.Hide();
        if (ViewModel.Detail is { } detail)
        {
            await detail.SetReminderCommand.ExecuteAsync(reminderAt);
        }
    }

    private async void RemoveReminderButton_Click(object sender, RoutedEventArgs e)
    {
        ReminderFlyout.Hide();
        if (ViewModel.Detail is { } detail)
        {
            await detail.SetReminderCommand.ExecuteAsync(null);
        }
    }

    // 繰り返し

    private async void RepeatPresetItem_Click(object sender, RoutedEventArgs e)
    {
        var rule = (sender as FrameworkElement)?.Tag switch
        {
            "Daily" => new RecurrenceRule(RecurrenceFrequency.Daily),
            "Weekdays" => new RecurrenceRule(RecurrenceFrequency.Weekly, 1, DaysOfWeek.Weekdays),
            "Weekly" => new RecurrenceRule(RecurrenceFrequency.Weekly),
            "Monthly" => new RecurrenceRule(RecurrenceFrequency.Monthly),
            "Yearly" => new RecurrenceRule(RecurrenceFrequency.Yearly),
            _ => null,
        };
        if (rule is not null && ViewModel.Detail is { } detail)
        {
            await detail.SetRecurrenceCommand.ExecuteAsync(rule);
        }
    }

    private async void RepeatCustomItem_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Detail is not { } detail)
        {
            return;
        }

        var rule = await ShowRecurrenceDialogAsync(detail.Recurrence, detail.DueDate ?? Today);
        if (rule is not null)
        {
            await detail.SetRecurrenceCommand.ExecuteAsync(rule);
        }
    }

    private async void RepeatNeverItem_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Detail is { } detail)
        {
            await detail.SetRecurrenceCommand.ExecuteAsync(null);
        }
    }

    private async void DeleteTaskButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedTask is { } task)
        {
            await ConfirmDeleteTaskAsync(task);
        }
    }

    private async void DeleteCompletedButton_Click(object sender, RoutedEventArgs e)
    {
        var count = ViewModel.CompletedTasks.Count;
        if (count == 0)
        {
            return;
        }

        var confirmed = await ConfirmAsync(
            Strings.GetString("DeleteCompletedDialog_Title"),
            Format("DeleteCompletedDialog_Content", count));
        if (confirmed)
        {
            await ViewModel.DeleteCompletedTasksCommand.ExecuteAsync(null);
        }
    }

    private async Task ConfirmDeleteTaskAsync(TaskItemViewModel task)
    {
        var confirmed = await ConfirmAsync(
            Strings.GetString("DeleteTaskDialog_Title"),
            Format("DeleteTaskDialog_Content", task.Title));
        if (confirmed)
        {
            await ViewModel.DeleteTaskCommand.ExecuteAsync(task);
        }
    }

    // ---- ダイアログ ----

    private async Task ShowNewListDialogAsync()
    {
        var nameBox = new TextBox { PlaceholderText = Strings.GetString("NewListDialog_Placeholder") };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = MainWindow.DialogTheme(XamlRoot),
            Title = Strings.GetString("NewListDialog_Title"),
            Content = nameBox,
            PrimaryButtonText = Strings.GetString("Dialog_Create"),
            CloseButtonText = Strings.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await DialogQueue.ShowAsync(dialog) == ContentDialogResult.Primary)
        {
            await ViewModel.CreateListCommand.ExecuteAsync(nameBox.Text);
        }
    }

    /// <summary>リストの名前を変えるダイアログ。名前を変えたら、ナビゲーションと見出しを更新する。</summary>
    private async Task ShowRenameListDialogAsync(NavItemViewModel nav)
    {
        var nameBox = new TextBox { Text = nav.Name, PlaceholderText = Strings.GetString("NewListDialog_Placeholder") };
        AutomationProperties.SetName(nameBox, Strings.GetString("NewListDialog_Placeholder"));

        // 開いたら名前をすべて選んでおき、そのまま打ち直せるようにする
        nameBox.Loaded += (_, _) =>
        {
            nameBox.Focus(FocusState.Programmatic);
            nameBox.SelectAll();
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = MainWindow.DialogTheme(XamlRoot),
            Title = Strings.GetString("RenameListDialog_Title"),
            Content = nameBox,
            PrimaryButtonText = Strings.GetString("Dialog_Save"),
            CloseButtonText = Strings.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };

        // 名前が空のあいだは保存できないようにする
        nameBox.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(nameBox.Text);

        if (await DialogQueue.ShowAsync(dialog) != ContentDialogResult.Primary
            || !await ViewModel.RenameListAsync(nav, nameBox.Text))
        {
            return;
        }

        RebuildNavItems();
        UpdateHeader();
    }

    /// <summary>繰り返しを細かく指定するダイアログ。キャンセルしたら null を返す。</summary>
    /// <param name="current">今の繰り返し。</param>
    /// <param name="baseDate">繰り返しが無いとき、週単位の曜日の初期値にする日（期限）。</param>
    private async Task<RecurrenceRule?> ShowRecurrenceDialogAsync(RecurrenceRule? current, DateOnly baseDate)
    {
        var intervalBox = new NumberBox
        {
            Header = Strings.GetString("RecurrenceDialog_Every"),
            Minimum = 1,
            Maximum = 999,
            Value = current?.Interval ?? 1,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
        };

        var frequencies = new[]
        {
            RecurrenceFrequency.Daily,
            RecurrenceFrequency.Weekly,
            RecurrenceFrequency.Monthly,
            RecurrenceFrequency.Yearly,
        };
        var unitBox = new ComboBox
        {
            Header = Strings.GetString("RecurrenceDialog_Unit"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = frequencies.Select(f => Strings.GetString($"RecurrenceUnit_{f}")).ToList(),
            SelectedIndex = Array.IndexOf(frequencies, current?.Frequency ?? RecurrenceFrequency.Weekly),
        };

        // 曜日（週単位のときだけ表示する）
        var days = current is { DaysOfWeek: not DaysOfWeek.None } ? current.DaysOfWeek : baseDate.DayOfWeek.ToFlag();
        var dayNames = DisplayCulture.DateTimeFormat.AbbreviatedDayNames;
        var dayButtons = Enum.GetValues<DayOfWeek>()
            .Select(d => new ToggleButton
            {
                Content = dayNames[(int)d],
                Tag = d,
                MinWidth = 40,
                IsChecked = days.Contains(d),
            })
            .ToList();
        var dayPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (var button in dayButtons)
        {
            dayPanel.Children.Add(button);
        }

        void UpdateDayPanel() =>
            dayPanel.Visibility = unitBox.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        UpdateDayPanel();
        unitBox.SelectionChanged += (_, _) => UpdateDayPanel();

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = MainWindow.DialogTheme(XamlRoot),
            Title = Strings.GetString("RecurrenceDialog_Title"),
            Content = new StackPanel { Spacing = 12, Children = { intervalBox, unitBox, dayPanel } },
            PrimaryButtonText = Strings.GetString("Dialog_Save"),
            CloseButtonText = Strings.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await DialogQueue.ShowAsync(dialog) != ContentDialogResult.Primary)
        {
            return null;
        }

        var frequency = frequencies[Math.Max(0, unitBox.SelectedIndex)];
        var interval = double.IsNaN(intervalBox.Value) ? 1 : (int)Math.Round(intervalBox.Value);
        var selectedDays = frequency == RecurrenceFrequency.Weekly
            ? dayButtons.Where(b => b.IsChecked == true).Aggregate(DaysOfWeek.None, (all, b) => all | ((DayOfWeek)b.Tag).ToFlag())
            : DaysOfWeek.None;
        return new RecurrenceRule(frequency, Math.Max(1, interval), selectedDays);
    }

    private async Task ConfirmDeleteListAsync(NavItemViewModel nav)
    {
        var confirmed = await ConfirmAsync(
            Strings.GetString("DeleteListDialog_Title"),
            Format("DeleteListDialog_Content", nav.Name));
        if (confirmed)
        {
            ViewModel.SelectedNavItem = nav;
            await ViewModel.DeleteSelectedListCommand.ExecuteAsync(null);
        }
    }

    private async Task<bool> ConfirmAsync(string title, string content)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = MainWindow.DialogTheme(XamlRoot),
            Title = title,
            Content = content,
            PrimaryButtonText = Strings.GetString("Dialog_Delete"),
            CloseButtonText = Strings.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await DialogQueue.ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    // ---- 日付と文字列 ----

    /// <summary>
    /// 日付や曜日の表示に使うカルチャ。画面の文字列と同じ言語にする。
    /// Windows の表示言語がアプリに無い言語（英語にフォールバックする）だと、英語の文の中に他の言語の曜日が混ざるため、
    /// 表示言語と文字列の言語が違うときは文字列のカルチャを使う。
    /// </summary>
    private static CultureInfo DisplayCulture => displayCulture ??= ResolveDisplayCulture();

    private static CultureInfo? displayCulture;

    private static CultureInfo ResolveDisplayCulture()
    {
        var ui = CultureInfo.CurrentUICulture;
        var name = Strings.GetString("DisplayCulture");
        if (name.Length == 0)
        {
            return ui;
        }

        try
        {
            var strings = CultureInfo.GetCultureInfo(name);
            return ui.TwoLetterISOLanguageName == strings.TwoLetterISOLanguageName ? ui : strings;
        }
        catch (CultureNotFoundException)
        {
            return ui;
        }
    }

    private static DateOnly Today => App.Services.GetRequiredService<IClock>().Today;

    private static DateTimeOffset ToDateTimeOffset(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeZoneInfo.Local.GetUtcOffset(date.ToDateTime(TimeOnly.MinValue)));

    /// <summary>「今日」「明日」「昨日」、または日付（今年なら年を省く）。</summary>
    private static string DateLabel(DateOnly date)
    {
        var today = Today;
        return (date.DayNumber - today.DayNumber) switch
        {
            0 => Strings.GetString("Date_Today"),
            1 => Strings.GetString("Date_Tomorrow"),
            -1 => Strings.GetString("Date_Yesterday"),
            _ => date.ToString(
                Strings.GetString(date.Year == today.Year ? "DateFormat_Short" : "DateFormat_Long"),
                DisplayCulture),
        };
    }

    /// <summary>繰り返しの説明（例: 「毎週」「2 週間ごと (月、水)」）。</summary>
    private static string DescribeRecurrence(RecurrenceRule rule)
    {
        var interval = Math.Max(1, rule.Interval);
        if (rule is { Frequency: RecurrenceFrequency.Weekly, Interval: <= 1, DaysOfWeek: DaysOfWeek.Weekdays })
        {
            return Strings.GetString("Recurrence_Weekdays");
        }

        var text = interval == 1
            ? Strings.GetString($"Recurrence_{rule.Frequency}")
            : Format($"Recurrence_Every_{rule.Frequency}", interval);

        if (rule.Frequency != RecurrenceFrequency.Weekly || rule.DaysOfWeek == DaysOfWeek.None)
        {
            return text;
        }

        var dayNames = DisplayCulture.DateTimeFormat.AbbreviatedDayNames;
        var days = Enum.GetValues<DayOfWeek>().Where(d => rule.DaysOfWeek.Contains(d)).Select(d => dayNames[(int)d]);
        return Format("Recurrence_DaysFormat", text, string.Join(Strings.GetString("DayListSeparator"), days));
    }

    private static string SmartListName(SmartListKind kind) => Strings.GetString($"SmartList_{kind}");

    private static string SmartListGlyph(SmartListKind kind) => kind switch
    {
        SmartListKind.MyDay => "",
        SmartListKind.Important => "",
        SmartListKind.Planned => "",
        SmartListKind.All => "",
        SmartListKind.Completed => "",
        _ => "",
    };

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Strings.GetString(key), args);
}
