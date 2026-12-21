using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.ViewModels;
using KotoList.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;

namespace KotoList.WinUI;

/// <summary>メイン ウィンドウ（タイトル バーと検索ボックス。中身は <see cref="Views.ShellPage"/>）。</summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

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
        AppWindow.Resize(new SizeInt32(1200, 780));

        ApplyTheme(App.Services.GetRequiredService<IAppSettings>().Theme);

        // 同期のきっかけ：前面に戻ったときと、前面にいる間の決まった間隔（同期の形式 4 章）。
        // 同期のきっかけはアプリに 1 つだけで、画面のスレッドで作る（ここが最初）
        if (FeatureFlags.IsSyncEnabled)
        {
            var sync = App.Services.GetRequiredService<SyncViewModel>();
            Activated += (_, e) =>
            {
                if (e.WindowActivationState == WindowActivationState.Deactivated)
                {
                    sync.OnDeactivated();
                }
                else
                {
                    sync.OnActivated();
                }
            };
        }
    }

    /// <summary>タスクを開く（通知から開いたとき）。</summary>
    public Task ShowTaskAsync(Guid taskId) => Shell.ShowTaskAsync(taskId);

    /// <summary>表示中の一覧を読み込み直す（通知から完了にしたときなど、画面の外でタスクを変えたとき）。</summary>
    public Task ReloadTasksAsync() => Shell.ViewModel.ReloadTasksCommand.ExecuteAsync(null);

    /// <summary>詳細ペインを閉じる。保存していないタイトルとメモは、保存し終わるまで待つ。</summary>
    public Task CloseDetailAsync() => Shell.ViewModel.CloseDetailAsync();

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
