using KotoList.Core.Abstractions;
using KotoList.Core.Services;
using KotoList.Data.Local;
using KotoList.Import.MsTodo;
using KotoList.ViewModels;
using KotoList.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Windows.Storage;

namespace KotoList.WinUI;

/// <summary>
/// アプリ。具象の実装の組み立て（DI の登録）はここだけで行う（設計書 4.1）。
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Microsoft Entra ID に登録したアプリのクライアント ID（To Do の取り込みで使う）。
    /// TODO(M4): アプリを登録して設定する。
    /// </summary>
    private const string MsTodoClientId = "";

    private readonly IHost host;
    private MainWindow? window;

    public App()
    {
        InitializeComponent();
        host = BuildHost();
    }

    /// <summary>DI のサービス。</summary>
    public static IServiceProvider Services => ((App)Current).host.Services;

    /// <summary>メイン ウィンドウ。</summary>
    public static Window? MainWindow => ((App)Current).window;

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        await host.StartAsync();

        // データベースを最新のスキーマにしてから画面を出す
        await host.Services.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync();

        window = new MainWindow();
        window.Activate();
    }

    private static IHost BuildHost()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
        });

        // TODO(M3): ローカルのファイルにも出す（個人情報やタスクの本文は記録しない。設計書 11 章）
        builder.Logging.AddDebug();

        var services = builder.Services;

        // Core
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IEntitlementService, FreeEntitlementService>();
        services.AddSingleton<TaskService>();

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

        return builder.Build();
    }
}
