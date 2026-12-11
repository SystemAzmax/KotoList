using KotoList.Core.Abstractions;
using KotoList.Core.Backup;
using KotoList.Core.Services;
using KotoList.Data.Local;
using KotoList.Import.MsTodo;
using KotoList.ViewModels;
using KotoList.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;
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

    private readonly IHost host;
    private readonly ILogger<App> logger;

    /// <summary>データベースとウィンドウの準備ができたら完了する（通知の処理はこれを待ってから行う）。</summary>
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private MainWindow? window;
    private DispatcherQueue? dispatcherQueue;
    private bool notificationReceived;

    public App()
    {
#if DEBUG
        ApplyLanguageArgument();
#endif
        InitializeComponent();
        host = BuildHost();
        logger = host.Services.GetRequiredService<ILogger<App>>();
        UnhandledException += (_, e) => LogUnhandledException(logger, e.Exception);
    }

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

        await host.StartAsync();

        // データベースを最新のスキーマにしてから画面を出す
        await host.Services.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync();

        // 画面を出すかどうかは起動の理由で決めるので、ここではまだ出さない
        window = new MainWindow();
        window.Closed += (_, _) => AppNotificationManager.Default.Unregister();
        ready.SetResult();

        if (activated.Kind == ExtendedActivationKind.AppNotification
            && activated.Data is AppNotificationActivatedEventArgs notification)
        {
            await HandleNotificationAsync(notification.Arguments);
        }
        else if (Environment.GetCommandLineArgs().Any(a => a.Contains(NotificationActivationArgument, StringComparison.Ordinal)))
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
            await host.Services.GetRequiredService<TaskService>().RescheduleRemindersAsync();
        }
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
                window.Activate();
                if (result.TaskId is { } taskId)
                {
                    await window.ShowTaskAsync(taskId);
                }
            }
            else if (window.Visible)
            {
                await window.ReloadTasksAsync();
            }
            else
            {
                Exit();
            }
        }
        catch (Exception ex)
        {
            LogNotificationFailed(logger, ex);
            if (!window.Visible)
            {
                Exit();
            }
        }
    }

#if DEBUG
    /// <summary>
    /// 開発用：起動の引数 <c>--language=en-US</c> で表示言語を変える（ストア用のスクリーンショットを言語ごとに撮るため）。
    /// Windows が覚えておくので、元に戻すときは <c>--language=</c>（空）で起動する。引数が無ければ何もしない。
    /// </summary>
    private static void ApplyLanguageArgument()
    {
        const string prefix = "--language=";
        var argument = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
        if (argument is null)
        {
            return;
        }

        var language = argument[prefix.Length..];
        if (language.Length == 0)
        {
            // Microsoft.Windows.Globalization 側は空の文字列を受け付けず、起動時に落ちるため、Windows の API で消す
            Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = "";
        }
        else
        {
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = language;
            var culture = new System.Globalization.CultureInfo(language);
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
            System.Globalization.CultureInfo.CurrentCulture = culture;
            System.Globalization.CultureInfo.CurrentUICulture = culture;
        }
    }
#endif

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
        services.AddSingleton<IEntitlementService, FreeEntitlementService>();
        services.AddSingleton<TaskService>();
        services.AddSingleton<ReminderNotificationActions>();
        services.AddSingleton<BackupService>();

        // 保存先はパッケージ版アプリのローカル フォルダー（設計書 11 章）
        var databasePath = Path.Combine(ApplicationData.Current.LocalFolder.Path, "kotolist.db");
        services.AddKotoListLocalData(databasePath);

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

        // ViewModel
        services.AddTransient<MainViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<MsTodoImportViewModel>();

        return builder.Build();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "起動しました: バージョン {Version}、起動の理由 {Kind}")]
    private static partial void LogLaunched(ILogger logger, string version, ExtendedActivationKind kind);

    [LoggerMessage(Level = LogLevel.Critical, Message = "処理されなかった例外")]
    private static partial void LogUnhandledException(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "通知の処理に失敗しました")]
    private static partial void LogNotificationFailed(ILogger logger, Exception exception);
}
