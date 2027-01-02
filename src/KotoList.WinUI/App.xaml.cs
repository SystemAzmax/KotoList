using KotoList.Core.Abstractions;
using KotoList.Core.Backup;
using KotoList.Core.Models;
using KotoList.Core.Services;
using KotoList.Data.Local;
using KotoList.Import.MsTodo;
using KotoList.Sync;
using KotoList.ViewModels;
using KotoList.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.Storage;

namespace KotoList.WinUI;

/// <summary>
/// アプリ。具象の実装の組み立て（DI の登録）はここだけで行う（設計書 4.1）。
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Microsoft Entra ID に登録したアプリのクライアント ID（To Do の取り込みで使う）。
    /// 秘密の値ではないので、コードに書いてよい（docs/BuildGuide.md「To Do の取り込み」）。
    /// </summary>
    private const string MsTodoClientId = "7c0aadf3-8cd7-4ef3-b5aa-c61d71b9b94f";

    /// <summary>
    /// 通知を押して起動したときに、Windows App SDK がコマンド ラインに付ける引数
    /// （Package.appxmanifest の com:ExeServer の Arguments）。
    /// </summary>
    private const string NotificationActivationArgument = "----AppNotificationActivated:";

    /// <summary>通知を押して起動したのに通知の内容が届かないとき、画面を出すまで待つ時間。</summary>
    private static readonly TimeSpan NotificationWaitTimeout = TimeSpan.FromSeconds(5);

    private static App? instance;

    /// <summary>もう一度起動された（2 つ目のアプリから知らされた）か。別のスレッドで変わる。</summary>
    private static volatile bool activatedAgain;

    private readonly IHost host;
    private readonly ILogger<App> logger;

    /// <summary>データベースとウィンドウの準備ができたら完了する（通知の処理はこれを待ってから行う）。</summary>
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private MainWindow? window;
    private DispatcherQueue? dispatcherQueue;
    private bool notificationReceived;
    private bool windowClosed;

    public App()
    {
        StartupDisplayLanguage = ReadStartupDisplayLanguage();
        ApplyDisplayLanguage(StartupDisplayLanguage);
        InitializeComponent();
        host = BuildHost();
        logger = host.Services.GetRequiredService<ILogger<App>>();
        UnhandledException += (_, e) =>
        {
            // async void の処理とコマンドの例外は、先に ErrorHandlingSynchronizationContext で受けている
            if (TryHandleOperationError(e.Exception))
            {
                e.Handled = true;
                return;
            }

            LogUnhandledException(logger, e.Exception);
        };
        instance = this;
    }

    /// <summary>通知を押して起動されたか。</summary>
    internal static bool IsNotificationLaunch =>
        Environment.GetCommandLineArgs().Any(a => a.Contains(NotificationActivationArgument, StringComparison.Ordinal));

    /// <summary>DI のサービス。</summary>
    public static IServiceProvider Services => ((App)Current).host.Services;

    /// <summary>メイン ウィンドウ。</summary>
    public static Window? MainWindow => ((App)Current).window;

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        // 通知を押して起動したときは、通知の内容が NotificationInvoked で届く。
        // 取りこぼさないよう、ほかの処理より先に登録する（GetActivatedEventArgs より前に呼ぶ必要がある）
        AppNotificationManager.Default.NotificationInvoked += OnNotificationInvoked;
        AppNotificationManager.Default.Register();
        var activated = AppInstance.GetCurrent().GetActivatedEventArgs();
        var version = Windows.ApplicationModel.Package.Current.Id.Version;
        LogLaunched(logger, $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}", activated.Kind);

        try
        {
            await host.StartAsync();

            // データベースを最新のスキーマにしてから画面を出す
            await host.Services.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync();
        }
        catch (Exception ex)
        {
            // 画面を出せないまま動き続けないよう、知らせて終わる
            LogInitializeFailed(logger, ex);
            var strings = new ResourceLoader();
            NativeWindow.ShowError(
                AppInfoProvider.GetProductName(),
                string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    strings.GetString("Startup_Failed"),
                    $"{ex.GetType().Name} (0x{ex.HResult:X8})"));
            ExitWithoutWindow();
            return;
        }

        // 画面を出すかどうかは起動の理由で決めるので、ここではまだ出さない
        window = new MainWindow();
        window.Closed += (_, _) =>
        {
            // このあとすぐにまた起動されたら、終わる途中のこのプロセスに知らせず、新しく画面を出してもらう
            windowClosed = true;
            SingleInstance.Release();
            AppNotificationManager.Default.Unregister();
        };
        ready.SetResult();

        if (activated.Kind == ExtendedActivationKind.AppNotification
            && activated.Data is AppNotificationActivatedEventArgs notification)
        {
            await HandleNotificationAsync(notification.Arguments);
        }
        else if (IsNotificationLaunch)
        {
            // 通知の内容は NotificationInvoked で届く。届かなかったときは画面を出す
            await Task.Delay(NotificationWaitTimeout);
            if (!notificationReceived)
            {
                window.Activate();
            }
        }
        else
        {
            window.Activate();

            // 通知の予約が消えていても元に戻るよう、起動のたびに予約し直す。
            // 通知の処理だけで起動したときは、処理のあとすぐ終了して予約し直しが途中で止まるおそれがあるので行わない
            try
            {
                await host.Services.GetRequiredService<TaskService>().RescheduleRemindersAsync();
            }
            catch (Exception ex) when (OperationError.Classify(ex) is not null)
            {
                // 予約は前のまま残っていることが多く、次の起動でまた行うので、知らせずに記録だけする
                LogRescheduleFailed(logger, ex);
            }
        }
    }

    /// <summary>
    /// もう一度起動されたとき（2 つ目のアプリから知らされたとき）に、画面を手前に出す。別のスレッドで呼ばれる。
    /// </summary>
    internal static void OnActivatedAgain()
    {
        // 画面を出す準備の途中なら、印だけを見て出す（HandleNotificationAsync）か、準備ができてから出す
        activatedAgain = true;
        if (instance is { } app)
        {
            app.dispatcherQueue?.TryEnqueue(async () =>
            {
                await app.ready.Task;
                if (!app.windowClosed)
                {
                    app.window!.KeepOpen();
                    app.window.BringToFront();
                }
            });
        }
    }

    /// <summary>
    /// 想定できる失敗（対象が消えていた、データが使用中、読み書きできない）なら、利用者に知らせて一覧を読み直す。
    /// アプリは終わらず、そのまま使い続けられる。画面のスレッドで呼ぶ。
    /// </summary>
    /// <returns>知らせたか。false なら想定していない例外。</returns>
    internal static bool TryHandleOperationError(Exception exception)
    {
        if (instance is not { IsWindowShown: true, window: { } window } app || OperationError.Classify(exception) is not { } kind)
        {
            return false;
        }

        LogOperationFailed(app.logger, kind, exception);
        _ = window.ShowOperationErrorAsync(exception, kind);
        return true;
    }

    /// <summary>
    /// 画面を出しているか（最小化しているときも含む。<see cref="Window.Visible"/> は、最小化すると false になる）。
    /// </summary>
    private bool IsWindowShown => !windowClosed && window is { AppWindow.IsVisible: true };

    /// <summary>画面を出さずに終わる。</summary>
    private void ExitWithoutWindow()
    {
        SingleInstance.Release();
        Exit();
    }

    private void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        // UI スレッドとは別のスレッドで呼ばれる
        var arguments = new Dictionary<string, string>(args.Arguments);
        dispatcherQueue?.TryEnqueue(async () => await HandleNotificationAsync(arguments));
    }

    /// <summary>
    /// リマインダーの通知を押したときの処理。「完了にする」「後で再通知」は画面を出さずに済ませ、
    /// 画面を出していなければ終了する。通知そのものを押したときは、画面を出してそのタスクを開く。
    /// </summary>
    private async Task HandleNotificationAsync(IDictionary<string, string> arguments)
    {
        notificationReceived = true;
        await ready.Task;
        var window = this.window!;

        try
        {
            var result = await host.Services.GetRequiredService<ReminderNotificationActions>()
                .HandleAsync(new Dictionary<string, string>(arguments));

            if (result.ShowWindow)
            {
                window.KeepOpen();
                window.Activate();
                if (result.TaskId is { } taskId)
                {
                    await window.ShowTaskAsync(taskId);
                }
            }
            else if (IsWindowShown)
            {
                await window.ReloadTasksAsync();
            }
            else if (activatedAgain)
            {
                window.Activate();
            }
            else
            {
                ExitWithoutWindow();
            }
        }
        catch (Exception ex)
        {
            LogNotificationFailed(logger, ex);
            if (!IsWindowShown)
            {
                if (activatedAgain)
                {
                    window.Activate();
                }
                else
                {
                    ExitWithoutWindow();
                }
            }
        }
    }

    /// <summary>起動したときに使った表示の言語（Windows の設定に合わせたときは null）。</summary>
    public static string? StartupDisplayLanguage { get; private set; }

    /// <summary>起動したときに実際に画面に使った言語（ja-JP か en-US）。</summary>
    public static string StartupResourceLanguage { get; private set; } = AppDisplayLanguage.English;

    /// <summary>
    /// 起動時の表示の言語を決める。保存した設定を使う。
    /// 開発用に、Debug ビルドでは起動の引数 <c>--language=en-US</c> があれば、そちらを優先する
    /// （ストア用のスクリーンショットを言語ごとに撮るため。設定は書き換えない）。
    /// </summary>
    private static string? ReadStartupDisplayLanguage()
    {
#if DEBUG
        const string prefix = "--language=";
        var argument = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
        if (argument is not null)
        {
            return AppDisplayLanguage.Normalize(argument[prefix.Length..]);
        }
#endif
        try
        {
            return new LocalAppSettings().DisplayLanguage;
        }
        catch (Exception ex)
        {
            // 読めなくても、Windows の設定に合わせて起動を続ける
            System.Diagnostics.Debug.WriteLine($"表示の言語の設定を読めませんでした: {ex}");
            return null;
        }
    }

    /// <summary>
    /// 画面の文字（resw）と書式の言語を指定する。ウィンドウを作る前に呼ぶ（MCP サーバーも、通知とエラーの文のために呼ぶ）。
    /// Windows の設定に合わせるときは、日本語の Windows なら日本語、それ以外は英語にする。
    /// </summary>
    /// <remarks>
    /// <see cref="Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride"/> を毎回指定する。
    /// WinAppSDK の Microsoft.Windows.Globalization のほうは空の文字で落ち、前の起動の値も残るため使わない。
    /// </remarks>
    internal static void ApplyDisplayLanguage(string? language)
    {
        var resourceLanguage = AppDisplayLanguage.ResourceLanguage(language, GetWindowsCulture());
        try
        {
            Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = resourceLanguage;
        }
        catch (Exception ex)
        {
            // 指定できないときは、Windows の言語の設定で選ばれた言語で表示を続ける。
            // 再起動の案内で比べる「起動したときの言語」も、その言語にする
            System.Diagnostics.Debug.WriteLine($"表示の言語を指定できませんでした: {ex}");
            resourceLanguage = AppDisplayLanguage.ResourceLanguage(null, GetWindowsCulture());
        }

        StartupResourceLanguage = resourceLanguage;

        // 日付と曜日の書式も、画面の言語に合わせる
        var culture = new System.Globalization.CultureInfo(resourceLanguage);
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
        System.Globalization.CultureInfo.CurrentCulture = culture;
        System.Globalization.CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>
    /// Windows の表示言語。アプリで指定した言語の影響を受けないよう、利用者の言語の一覧の先頭を使う。
    /// </summary>
    internal static System.Globalization.CultureInfo GetWindowsCulture()
    {
        try
        {
            var first = Windows.System.UserProfile.GlobalizationPreferences.Languages.FirstOrDefault();
            if (!string.IsNullOrEmpty(first))
            {
                return new System.Globalization.CultureInfo(first);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Windows の表示言語を取得できませんでした: {ex}");
        }

        return System.Globalization.CultureInfo.CurrentUICulture;
    }

    /// <summary>
    /// アプリを起動し直す。成功すると戻らない。
    /// </summary>
    /// <returns>起動し直せなかった理由。</returns>
    public static string Restart() => AppInstance.Restart(string.Empty).ToString();

    private static IHost BuildHost()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
        });

        // ローカルのファイルにも出す（個人情報やタスクの本文は記録しない。設計書 11 章）。
        // EF Core などのライブラリは、SQL を実行するたびに記録して多くなるので、警告以上だけにする
        builder.Logging.AddDebug();
        builder.Logging.AddProvider(new FileLoggerProvider(
            Path.Combine(ApplicationData.Current.LocalFolder.Path, "Logs"),
            LogLevel.Information));
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);

        var services = builder.Services;

        // Core
        services.AddSingleton<IClock, SystemClock>();
        // Windows 版は同期も含めてすべて無料なので、常に「購入済み」と答える（設計書 10.2）
        services.AddSingleton<IEntitlementService, FreeEntitlementService>();
        // AI 連携の書くツールは、アドオンで使えるようになる（設計メモ 6 章）
        services.AddAiToolsEntitlement(() => MainWindow is { } w ? WinRT.Interop.WindowNative.GetWindowHandle(w) : 0);
        services.AddSingleton<TaskService>();
        services.AddSingleton<ILocalChangeGate>(sp => sp.GetRequiredService<TaskService>());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ReminderNotificationActions>();
        services.AddSingleton<BackupService>();

        // 保存先はパッケージ版アプリのローカル フォルダー（設計書 11 章）
        var databasePath = Path.Combine(ApplicationData.Current.LocalFolder.Path, "kotolist.db");
        services.AddKotoListLocalData(databasePath);

        // 端末間の同期（同期の形式。設計書 10 章）。端末の ID などは、バックアップに入らないよう別のファイルに置く
        services.AddSingleton<ISyncDeviceStateStore>(sp => new SyncDeviceStateStore(
            Path.Combine(ApplicationData.Current.LocalFolder.Path, SyncDeviceStateStore.FileName),
            MachineKey.GetCurrent,
            sp.GetRequiredService<ILogger<SyncDeviceStateStore>>()));
        services.AddSingleton<ISyncService>(sp => new SyncService(
            sp.GetRequiredService<ISyncRepository>(),
            sp.GetRequiredService<ISyncDeviceStateStore>(),
            sp.GetRequiredService<ILocalChangeGate>(),
            sp.GetRequiredService<IReminderScheduler>(),
            sp.GetRequiredService<IClock>(),
            SyncLocation.Detect,
            logger: sp.GetRequiredService<ILogger<SyncService>>()));

        // To Do の取り込み
        services.AddKotoListMsTodoImport(o =>
        {
            o.ClientId = MsTodoClientId;
            o.ParentWindowProvider = () => MainWindow is { } w ? WinRT.Interop.WindowNative.GetWindowHandle(w) : 0;
        });

        // Windows 固有のサービス
        services.AddSingleton<IReminderScheduler, ToastReminderScheduler>();
        services.AddSingleton<IAppSettings, LocalAppSettings>();
        services.AddSingleton<ISoundEffects, MediaSoundEffects>();
        services.AddSingleton<ISyncPrompts, SyncPrompts>();

        // ViewModel
        services.AddTransient<MainViewModel>();
        services.AddTransient(sp => new SettingsViewModel(
            sp.GetRequiredService<IAppSettings>(),
            StartupDisplayLanguage,
            StartupResourceLanguage,
            language => AppDisplayLanguage.ResourceLanguage(language, GetWindowsCulture())));
        services.AddTransient<MsTodoImportViewModel>();
        services.AddTransient<AiToolsViewModel>();

        // 同期のきっかけは、アプリに 1 つだけ（画面のスレッドで作る）
        services.AddSingleton<SyncViewModel>();

        return builder.Build();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "起動しました: バージョン {Version}、起動の理由 {Kind}")]
    private static partial void LogLaunched(ILogger logger, string version, ExtendedActivationKind kind);

    [LoggerMessage(Level = LogLevel.Critical, Message = "処理されなかった例外")]
    private static partial void LogUnhandledException(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Critical, Message = "データの準備ができないため、起動できませんでした")]
    private static partial void LogInitializeFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "操作に失敗しました: {Kind}")]
    private static partial void LogOperationFailed(ILogger logger, OperationErrorKind kind, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "リマインダーを予約し直せませんでした")]
    private static partial void LogRescheduleFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "通知の処理に失敗しました")]
    private static partial void LogNotificationFailed(ILogger logger, Exception exception);
}
