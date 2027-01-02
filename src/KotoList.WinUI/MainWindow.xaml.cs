using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using KotoList.ViewModels;
using KotoList.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace KotoList.WinUI;

/// <summary>メイン ウィンドウ（タイトル バーと検索ボックス。中身は <see cref="Views.ShellPage"/>）。</summary>
public sealed partial class MainWindow : Window
{
    /// <summary>開いている間に、日付が変わったかを確かめる間隔。</summary>
    private static readonly TimeSpan DayCheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>「保存せずに閉じる」が選ばれたあと、もう一度だけ保存を試す時間の上限。</summary>
    private static readonly TimeSpan LastSaveTimeout = TimeSpan.FromSeconds(2);

    /// <summary>閉じる前などの保存がこれより長くかかったら、待っていることを表示する。</summary>
    private static readonly TimeSpan SavingOverlayDelay = TimeSpan.FromSeconds(1);

    /// <summary>タイトル バーで、検索ボックスのほかに使う幅（アイコン、余白、最小化・最大化・閉じるボタン）。</summary>
    private const double TitleBarReservedWidth = 280;

    /// <summary>起動したときの大きさ（拡大率 100% のときの px）。</summary>
    private static readonly SizeInt32 InitialSize = new(1200, 780);

    /// <summary>ウィンドウの最小の幅（拡大率 100% のときの px）。メニューを開いたままでも、設定の画面のボタンが 1 列で収まる幅。</summary>
    private const double MinimumWidth = 520;

    private readonly ILogger<MainWindow> logger = App.Services.GetRequiredService<ILogger<MainWindow>>();
    private readonly DispatcherQueueTimer dayCheckTimer;

    /// <summary>最小の幅を決めたときの拡大率。まだ決めていなければ 0。</summary>
    private double minimumWidthScale;

    /// <summary>閉じる前の保存をしている途中か。</summary>
    private bool savingBeforeClose;

    /// <summary>閉じる前、再起動の前、バックアップの読み込みの前の保存。</summary>
    private readonly SaveBeforeExit saver;

    /// <summary>待っていることを表示している保存の数。</summary>
    private int savingOverlays;

    /// <summary>待っていることを表示する前に、カーソルがあった部品。</summary>
    private UIElement? focusedBeforeSaving;

    /// <summary>残っている入力の確認が済んで、閉じてよいか。</summary>
    private bool canClose;

    public MainWindow()
    {
        InitializeComponent();
        saver = new SaveBeforeExit(Shell.ViewModel, App.Services.GetRequiredService<TaskService>(), WhenQueueIsEmptyAsync);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        // タイトルバーとタスクバーに出るアプリ名。画面の文字列の言語に合わせて日本語名と英語名を切り替える
        AppWindow.Title = AppInfoProvider.GetProductName();
        // Alt+Tab などに出るウィンドウのアイコン。bin の win-x64 フォルダーから登録したときは Assets が無いので、あるときだけ設定する
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "KotoList.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }
        ApplyInitialBounds();

        // 最小の幅。拡大率は画面を読み込んだあとに分かり、拡大率の違うモニターへ移すと変わる
        ((FrameworkElement)Content).Loaded += (sender, _) =>
        {
            var xamlRoot = ((FrameworkElement)sender).XamlRoot;
            ApplyMinimumWidth(xamlRoot.RasterizationScale);
            xamlRoot.Changed += (root, _) => ApplyMinimumWidth(root.RasterizationScale);
        };

        ApplyTheme(App.Services.GetRequiredService<IAppSettings>().Theme);

        // 同期のきっかけ：前面に戻ったときと、前面にいる間の決まった間隔（同期の形式 4 章）。
        // 同期のきっかけはアプリに 1 つだけで、画面のスレッドで作る（ここが最初）
        var sync = App.Services.GetRequiredService<SyncViewModel>();
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                sync.OnDeactivated();
            }
            else
            {
                RefreshIfDayChanged();
                sync.OnActivated();
            }
        };

        // 前面にいなくても、開いたまま日付が変わったら一覧を新しくする。
        // スリープや時計の変更でもずれないよう、真夜中まで待つのではなく、決まった間隔で日付を比べる
        dayCheckTimer = DispatcherQueue.CreateTimer();
        dayCheckTimer.Interval = DayCheckInterval;
        dayCheckTimer.Tick += (_, _) => RefreshIfDayChanged();
        dayCheckTimer.Start();
        Closed += (_, _) => dayCheckTimer.Stop();
        AppWindow.Closing += AppWindow_Closing;
    }

    /// <summary>画面を出して、いちばん手前にする（最小化していたら元に戻す）。</summary>
    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
        NativeWindow.BringToFront(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    /// <summary>もう一度起動されたか、通知から開かれた。閉じる前の保存をしている途中なら、閉じるのをやめる。</summary>
    public void KeepOpen() => saver.RequestStay();

    /// <summary>操作に失敗したことを知らせ、一覧を読み直す。</summary>
    public Task ShowOperationErrorAsync(Exception exception, OperationErrorKind kind) =>
        saver.TryHold(exception, kind)
            ? Task.CompletedTask
            : Shell.ShowOperationErrorAsync(kind, OperationError.KeepsInput(exception, kind));

    /// <summary>画面のスレッドのキューが空くまで待つ（終わった操作の例外が、キューを通って届くのを待つため）。</summary>
    private Task WhenQueueIsEmptyAsync()
    {
        var empty = new TaskCompletionSource();
        return DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, empty.SetResult) ? empty.Task : Task.CompletedTask;
    }

    /// <summary>タスクを開く（通知から開いたとき）。</summary>
    public Task ShowTaskAsync(Guid taskId) => Shell.ShowTaskAsync(taskId);

    /// <summary>表示中の一覧を読み込み直す（通知から完了にしたときなど、画面の外でタスクを変えたとき）。</summary>
    public Task ReloadTasksAsync() => Shell.ViewModel.ReloadTasksCommand.ExecuteAsync(null);

    /// <summary>詳細ペインを閉じる。保存していない入力は保存し、進行中の変更が終わるまで待つ。できなければ例外にする。</summary>
    public async Task CloseDetailAsync()
    {
        try
        {
            await ShowWhileSavingAsync(saver.CloseDetailAsync());
        }
        finally
        {
            await ReloadAfterFailureAsync();
        }
    }

    /// <summary>
    /// 保存できていない入力と、<see cref="CloseDetailAsync"/> の間に完了できなかった操作があることを知らせる文（前の文に続けて出す）。無ければ空。
    /// </summary>
    public string DescribeUnsavedChanges() => Shell.DescribeUnsavedInput() + Views.ShellPage.DescribeFailedOperation(saver.TakeFailedOperation());

    /// <summary>To Do からの取り込みのダイアログを出す。</summary>
    public Task ShowMsTodoImportAsync() => Shell.ShowMsTodoImportAsync();

    /// <summary>データを置き換えた（インポートした）あとに、リストと一覧を読み込み直す。</summary>
    public Task ReloadAllAsync() => Shell.ReloadAllAsync();

    /// <summary>
    /// ダイアログに使うテーマ。ContentDialog はウィンドウの中身のテーマを引き継がないため、作るたびに指定する。
    /// </summary>
    public static ElementTheme DialogTheme(XamlRoot? xamlRoot) =>
        (xamlRoot?.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;

    /// <summary>テーマを画面とタイトル バー（最小化・閉じるボタン）に反映する。</summary>
    public void ApplyTheme(AppTheme theme)
    {
        if (Content is FrameworkElement root)
        {
            root.RequestedTheme = theme switch
            {
                AppTheme.Light => ElementTheme.Light,
                AppTheme.Dark => ElementTheme.Dark,
                _ => ElementTheme.Default,
            };
        }

        AppWindow.TitleBar.PreferredTheme = theme switch
        {
            AppTheme.Light => TitleBarTheme.Light,
            AppTheme.Dark => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    /// <summary>起動したときの大きさを、画面の拡大率に合わせて決める。</summary>
    private void ApplyInitialBounds()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        var scale = NativeWindow.GetScale(WinRT.Interop.WindowNative.GetWindowHandle(this));
        var bounds = WindowBounds.FitInitial(
            AppWindow.Position.X,
            AppWindow.Position.Y,
            InitialSize.Width,
            InitialSize.Height,
            scale,
            new WindowBounds(area.X, area.Y, area.Width, area.Height));
        AppWindow.MoveAndResize(new RectInt32(bounds.X, bounds.Y, bounds.Width, bounds.Height));
    }

    /// <summary>ウィンドウの最小の幅を、画面の拡大率に合わせて決める。</summary>
    private void ApplyMinimumWidth(double scale)
    {
        // XamlRoot.Changed は大きさが変わったときにも来るので、拡大率が変わったときだけ決め直す
        if (scale == minimumWidthScale || AppWindow.Presenter is not OverlappedPresenter presenter)
        {
            return;
        }

        minimumWidthScale = scale;
        presenter.PreferredMinimumWidth = (int)Math.Ceiling(MinimumWidth * scale);
    }

    /// <summary>
    /// 入力欄にカーソルがあるまま閉じても入力が消えないよう、残っている入力を保存してから閉じる。
    /// 保存できなければ、保存せずに閉じるかを選んでもらう。
    /// </summary>
    private async void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (canClose || (!savingBeforeClose && !saver.IsNeeded))
        {
            return;
        }

        // 保存は待つ必要があるので、いったん止めて、終わってから閉じる
        args.Cancel = true;
        if (savingBeforeClose)
        {
            return;
        }

        savingBeforeClose = true;
        saver.BeginHolding();
        try
        {
            canClose = await SaveBeforeCloseAsync();
        }
        catch (Exception ex)
        {
            // 確認のダイアログも出せないときは、閉じられなくならないよう、そのまま閉じる
            LogCloseConfirmationFailed(logger, ex);
            canClose = true;
        }
        finally
        {
            saver.EndHolding();
            savingBeforeClose = false;
        }

        if (canClose)
        {
            Close();
        }
        else if (saver.TakeFailedOperation() is { } kind)
        {
            BringToFront();
            await Shell.ShowOperationErrorAsync(kind);
        }
        else
        {
            await ReloadAfterFailureAsync();
        }
    }

    /// <summary>失敗を知らせずに預かっていたら、画面を実際のデータに合わせる（知らせるときは、そのときに読み直す）。</summary>
    private async Task ReloadAfterFailureAsync()
    {
        if (!saver.HasHeldFailure)
        {
            return;
        }

        try
        {
            await Shell.ViewModel.ReloadAfterExternalChangeAsync();
        }
        catch (Exception ex)
        {
            LogReloadAfterFailureFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "操作に失敗したあとの読み直しに失敗しました")]
    private static partial void LogReloadAfterFailureFailed(ILogger logger, Exception exception);

    /// <returns>閉じてよいか。</returns>
    private async Task<bool> SaveBeforeCloseAsync()
    {
        try
        {
            await ShowWhileSavingAsync(saver.SaveAsync());

            // 完了や削除などに失敗していたら、閉じずに知らせる（閉じると、失敗したことが分からないため）
            return saver.FailedOperation is null && !saver.IsStayRequested;
        }
        catch (Exception ex)
        {
            LogSaveBeforeCloseFailed(logger, ex);
            if (saver.IsStayRequested && OperationError.Classify(ex) is { } kind)
            {
                // 閉じるのをやめたので、閉じるかは確かめずに、ふつうの失敗として知らせる
                _ = saver.TakeFailedOperation();
                await Shell.ShowOperationErrorAsync(kind);
                return false;
            }

            // 最小化したまま、タスクバーから閉じたときも、ダイアログが見えるようにする
            BringToFront();
            if (!await Shell.ConfirmCloseWithoutSavingAsync(OperationError.Classify(ex), saver.TakeFailedOperation()))
            {
                return false;
            }

            // ダイアログを出している間に、保存できるようになっていることがある。閉じると決めているので、長くは待たない
            await Task.WhenAny(saver.SaveAsync(LastSaveTimeout), Task.Delay(LastSaveTimeout));
            return true;
        }
    }

    /// <summary>保存が終わるのを待つ。長くかかるときは、待っていることを表示して、画面を操作できないようにする。</summary>
    private async Task ShowWhileSavingAsync(Task saving)
    {
        if (await Task.WhenAny(saving, Task.Delay(SavingOverlayDelay)) == saving)
        {
            await saving;
            return;
        }

        ShowSavingOverlay();
        try
        {
            await saving;
        }
        finally
        {
            HideSavingOverlay();
        }
    }

    private void ShowSavingOverlay()
    {
        if (savingOverlays++ > 0)
        {
            return;
        }

        SavingOverlay.Visibility = Visibility.Visible;
        SavingRing.IsActive = true;

        // 入力欄に文字が入らないよう、カーソルを移す。ダイアログを開いているときは、ダイアログから外さない
        var root = Content.XamlRoot;
        focusedBeforeSaving = null;
        if (VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Count == 0)
        {
            focusedBeforeSaving = FocusManager.GetFocusedElement(root) as UIElement;
            SavingOverlay.UpdateLayout();
            SavingMessage.Focus(FocusState.Programmatic);
        }

        FrameworkElementAutomationPeer.CreatePeerForElement(SavingMessage)
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void HideSavingOverlay()
    {
        if (--savingOverlays > 0)
        {
            return;
        }

        SavingRing.IsActive = false;
        SavingOverlay.Visibility = Visibility.Collapsed;
        focusedBeforeSaving?.Focus(FocusState.Programmatic);
        focusedBeforeSaving = null;
    }

    /// <summary>待っていることを表示している間は、キー操作（ショートカットも）を受け付けない。</summary>
    private void Root_PreviewKeyDown(object sender, KeyRoutedEventArgs e) => e.Handled |= savingOverlays > 0;

    [LoggerMessage(Level = LogLevel.Error, Message = "閉じる前に、残っている入力を保存できませんでした")]
    private static partial void LogSaveBeforeCloseFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "保存せずに閉じるかを確かめるダイアログを出せませんでした")]
    private static partial void LogCloseConfirmationFailed(ILogger logger, Exception exception);

    /// <summary>日付が変わっていたら、一覧を読み込み直す。失敗しても、次の間隔でまた試す。</summary>
    private async void RefreshIfDayChanged()
    {
        try
        {
            await Shell.RefreshIfDayChangedAsync();
        }
        catch (Exception ex)
        {
            LogDayChangeRefreshFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "日付が変わったあとの一覧の読み込み直しに失敗しました")]
    private static partial void LogDayChangeRefreshFailed(ILogger logger, Exception exception);

    /// <summary>
    /// 検索ボックスの最小の幅を決める。ウィンドウが狭いときは、アイコンと最小化・閉じるボタンの間に収まるまで縮める。
    /// </summary>
    private void AppTitleBar_SizeChanged(object sender, SizeChangedEventArgs e) =>
        SearchBox.MinWidth = Math.Clamp(e.NewSize.Width - TitleBarReservedWidth, 160, 320);

    private void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) =>
        Shell.ViewModel.SearchCommand.Execute(args.QueryText);

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        // 検索ボックスを空にしたら、検索をやめる
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput
            && string.IsNullOrEmpty(sender.Text)
            && Shell.ViewModel.IsSearching)
        {
            Shell.ViewModel.SearchCommand.Execute(null);
        }
    }

    private void FocusSearch_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SearchBox.Focus(FocusState.Keyboard);
        args.Handled = true;
    }
}
