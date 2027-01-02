using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using KotoList.Core.Backup;
using KotoList.Core.Models;
using KotoList.Mcp;
using KotoList.ViewModels;
using KotoList.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;

namespace KotoList.WinUI.Views;

/// <summary>設定画面（テーマ、表示の言語、起動時に表示するリスト、効果音、同期、バックアップ、バージョン情報。設計書 7.6、7.7、10 章）。</summary>
public sealed partial class SettingsView : UserControl
{
    private static readonly ResourceLoader Strings = new();

    /// <summary>アプリ実行エイリアス（Package.appxmanifest と Package.Debug.appxmanifest の uap5:ExecutionAlias）。</summary>
#if DEBUG
    private const string McpAlias = "kotolist-dev";
#else
    private const string McpAlias = "kotolist";
#endif

    private readonly BackupService backup;
    private readonly ILogger<SettingsView> logger;

    public SettingsView()
    {
        ViewModel = App.Services.GetRequiredService<SettingsViewModel>();
        Sync = App.Services.GetRequiredService<SyncViewModel>();
        AiTools = App.Services.GetRequiredService<AiToolsViewModel>();
        backup = App.Services.GetRequiredService<BackupService>();
        logger = App.Services.GetRequiredService<ILogger<SettingsView>>();
        InitializeComponent();

        // 「日本語」「English」は、どちらの言語の画面でもこの書き方で出す（XAML に日本語を直接書かないため、コードで入れる）
        LanguageJapaneseItem.Content = AppDisplayLanguage.JapaneseName;
        LanguageEnglishItem.Content = AppDisplayLanguage.EnglishName;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    public SettingsViewModel ViewModel { get; }

    /// <summary>同期の状態（アプリに 1 つだけのもの）。</summary>
    public SyncViewModel Sync { get; }

    /// <summary>AI 連携の書くツールの状態。</summary>
    public AiToolsViewModel AiTools { get; }

    // ---- AI 連携（docs\ことリスト MCPサーバーの設計メモ.md の 6 章） ----

    /// <summary>Claude Code に登録するコマンド。</summary>
    public static string ClaudeCodeCommand => McpRegistration.CreateClaudeCodeCommand(McpAlias);

    public static string AiToolsStatusText(AiToolsStatus status) => Strings.GetString($"AiToolsStatus_{status}");

    /// <summary>書くツールを使えるかを確かめ直す（設定画面を開いたとき）。</summary>
    public async void RefreshAiTools()
    {
        AiToolsInfoBar.IsOpen = false;
        await AiTools.RefreshAsync();
    }

    private void CopyMcpCommandButton_Click(object sender, RoutedEventArgs e) => CopyRegistration(ClaudeCodeCommand);

    private void CopyMcpJsonButton_Click(object sender, RoutedEventArgs e) => CopyRegistration(McpRegistration.CreateConfigJson(McpAlias));

    private void CopyRegistration(string text)
    {
        var copied = true;
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch (Exception ex)
        {
            // ほかのアプリがクリップボードを使っているときなど
            LogCopyFailed(logger, ex);
            copied = false;
        }

        AiToolsInfoBar.Severity = copied ? InfoBarSeverity.Success : InfoBarSeverity.Error;
        AiToolsInfoBar.Message = Strings.GetString(copied ? "AiTools_Copied" : "AiTools_CopyFailed");
        AiToolsInfoBar.IsOpen = true;
    }

    // ---- 同期（設計書 10 章、同期の形式） ----

    /// <summary>同期の設定を読み直す（設定画面を開いたとき）。</summary>
    public async void RefreshSync()
    {
        try
        {
            await Sync.LoadSettingsAsync();
        }
        catch (Exception ex)
        {
            LogSyncSettingsFailed(logger, ex);
        }
    }

    public static int SyncTargetIndex(SyncTarget target) => (int)target;

    private void SetSyncTargetIndex(int index)
    {
        // 選択が外れただけ（-1）のときは変えない
        if (index >= 0 && Enum.IsDefined((SyncTarget)index))
        {
            Sync.Target = (SyncTarget)index;
        }
    }

    public static string SyncFolderText(string? folderPath) => Format("Sync_FolderFormat", folderPath ?? "");

    public static string SyncStatusText(SyncStatus status) => Strings.GetString($"SyncStatus_{status}");

    public static string LastSyncedText(DateTimeOffset? lastSyncedAt) =>
        lastSyncedAt is { } at ? Format("Sync_LastSyncedFormat", at.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)) : "";

    public static string UnreadableText(int count) => Format("Sync_UnreadableFormat", count);

    public static Visibility VisibleIfPositive(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public static int ThemeIndex(AppTheme theme) => (int)theme;

    private void ThemeRadioButtons_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 並びは AppTheme の値と同じ（システム、ライト、ダーク）
        if (sender is RadioButtons { SelectedIndex: >= 0 } buttons && Enum.IsDefined((AppTheme)buttons.SelectedIndex))
        {
            ViewModel.Theme = (AppTheme)buttons.SelectedIndex;
        }
    }

    public static int LanguageIndex(string? language) => AppDisplayLanguage.IndexOf(language);

    private void SetLanguageIndex(int index)
    {
        // 選択が外れただけ（-1）のときは変えない
        if (index >= 0)
        {
            ViewModel.DisplayLanguage = AppDisplayLanguage.At(index);
        }
    }

    /// <summary>
    /// 「今すぐ再起動」。詳細ペインの編集中の内容を保存し、確かめてから起動し直す。
    /// </summary>
    private async void RestartButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is not MainWindow window)
        {
            return;
        }

        // バックアップの書き出し・読み込みの途中は断る
        if (!ExportButton.IsEnabled)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = MainWindow.DialogTheme(XamlRoot),
            Title = Strings.GetString("RestartDialog_Title"),
            Content = new TextBlock { Text = Strings.GetString("LanguageRestartInfoBar/Message"), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = Strings.GetString("RestartDialog_Restart"),
            CloseButtonText = Strings.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await DialogQueue.ShowAsync(dialog) != ContentDialogResult.Primary)
        {
            return;
        }

        RestartButton.IsEnabled = false;
        try
        {
            await window.CloseDetailAsync();
            LogRestarting(logger, ViewModel.DisplayLanguage ?? "system");
            var reason = App.Restart();

            // 戻ってきたときは、起動し直せなかった
            LogRestartFailed(logger, reason);
            await ShowMessageAsync(Strings.GetString("RestartDialog_Title"), Format("Restart_Failed", reason));
        }
        catch (Exception ex)
        {
            // 詳細ペインの保存に失敗したときなど。起動し直さずに知らせる
            LogRestartError(logger, ex);
            try
            {
                // 保存できなかったものがあるときは、閉じると入力が消えるので、閉じるようには案内しない
                var unsaved = window.DescribeUnsavedChanges();
                await ShowMessageAsync(
                    Strings.GetString("RestartDialog_Title"),
                    unsaved.Length > 0 ? Strings.GetString("Restart_UnsavedInput") + unsaved : Format("Restart_Failed", ex.Message));
            }
            catch (Exception dialogError)
            {
                // 知らせるダイアログも出せないとき（ほかのダイアログを表示中など）は、記録だけにする
                LogRestartError(logger, dialogError);
            }
        }
        finally
        {
            RestartButton.IsEnabled = true;
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.Theme) && App.MainWindow is MainWindow window)
        {
            window.ApplyTheme(ViewModel.Theme);
        }
    }

    // ---- To Do からの取り込み（設計書 9 章） ----

    private async void MsTodoImportButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is MainWindow window)
        {
            await window.ShowMsTodoImportAsync();
        }
    }

    // ---- バックアップ（設計書 7.6） ----

    private async void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is not { } window)
        {
            return;
        }

        var picker = new FileSavePicker(window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Format("Backup_FileNameFormat", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
            DefaultFileExtension = ".json",
            FileTypeChoices = { { Strings.GetString("Backup_FileType"), [".json"] } },
        };
        var picked = await picker.PickSaveFileAsync();
        if (picked is null)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var file = await backup.ExportToFileAsync(picked.Path);
            LogExported(logger, file.ListCount, file.TaskCount);
            ShowResult(InfoBarSeverity.Success, Format("Backup_Exported", file.ListCount, file.TaskCount));
        }
        catch (InvalidBackupException ex)
        {
            LogInvalid(logger, ex.Kind);
            ShowResult(InfoBarSeverity.Error, Strings.GetString("Backup_ExportInvalid"));
        }
        catch (Exception ex)
        {
            LogFailed(logger, ex.GetType().FullName, ex.HResult);
            ShowResult(InfoBarSeverity.Error, Strings.GetString("Backup_ExportFailed"));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void ImportButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is not MainWindow window)
        {
            return;
        }

        var picker = new FileOpenPicker(window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            FileTypeFilter = { ".json" },
        };
        var picked = await picker.PickSingleFileAsync();
        if (picked is null)
        {
            return;
        }

        SetBusy(true);
        try
        {
            // 読み込んで中身を確かめてから、置き換えてよいか確認する
            BackupFile file;
            try
            {
                await using var stream = File.OpenRead(picked.Path);
                file = await backup.ReadAsync(stream);
            }
            catch (InvalidBackupException ex)
            {
                LogInvalid(logger, ex.Kind);
                ShowResult(InfoBarSeverity.Error, Strings.GetString($"Backup_Invalid_{ex.Kind}"));
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogFailed(logger, ex.GetType().FullName, ex.HResult);
                ShowResult(InfoBarSeverity.Error, Strings.GetString("Backup_ReadFailed"));
                return;
            }

            if (!await ConfirmReplaceAsync(file))
            {
                return;
            }

            // 読み込みと同期が重ならないよう、読み込み終わるまで同期を止める。読み込めたら、
            // 次の同期を「この端末のデータを使う」として行う（同期の形式 3.8）
            var restored = false;
            try
            {
                try
                {
                    await Sync.BeginBackupRestoreAsync();

                    // 詳細ペインの編集中の内容が、置き換えたデータを上書きしないよう、先に保存して閉じる
                    await window.CloseDetailAsync();
                    await backup.RestoreAsync(file);
                    restored = true;
                }
                catch (Exception ex)
                {
                    LogFailed(logger, ex.GetType().FullName, ex.HResult);
                    ShowResult(InfoBarSeverity.Error, Strings.GetString("Backup_ImportFailed") + window.DescribeUnsavedChanges());
                    return;
                }

                LogImported(logger, file.ListCount, file.TaskCount);
                await window.ReloadAllAsync();
                ShowResult(InfoBarSeverity.Success, Format("Backup_Imported", file.ListCount, file.TaskCount));
            }
            finally
            {
                await EndBackupRestoreAsync(restored);
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task EndBackupRestoreAsync(bool restored)
    {
        try
        {
            await Sync.EndBackupRestoreAsync(restored);
        }
        catch (Exception ex)
        {
            LogSyncSettingsFailed(logger, ex);
        }
    }

    private async Task<bool> ConfirmReplaceAsync(BackupFile file)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = MainWindow.DialogTheme(XamlRoot),
            Title = Strings.GetString("ImportDialog_Title"),
            Content = new TextBlock
            {
                Text = Format(
                    "ImportDialog_Content",
                    file.ExportedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture),
                    file.ListCount,
                    file.TaskCount)
                    + (Sync.IsEnabled ? "\n\n" + Strings.GetString("ImportDialog_SyncNote") : ""),
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = Strings.GetString("Dialog_Replace"),
            CloseButtonText = Strings.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await DialogQueue.ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    // ---- アプリの情報（StoreReleaseKit の「アプリの情報」の 6 つのボタン） ----

    /// <summary>
    /// 「このアプリについて」ボタンのクリックイベントを処理します。
    /// アプリ名・バージョン・著作権表記をダイアログで表示します。
    /// </summary>
    private async void AboutButton_Click(object sender, RoutedEventArgs e)
    {
        await ShowMessageAsync(
            Format("AboutDialog_TitleFormat", AppInfoProvider.GetProductName()),
            AppInfoProvider.CreateAboutMessage());
    }

    /// <summary>
    /// 「ライセンス情報」ボタンのクリックイベントを処理します。
    /// 使用しているソフトウェアのライセンス表示のファイルを、既定のアプリで開きます。
    /// </summary>
    private async void LicenseButton_Click(object sender, RoutedEventArgs e)
    {
        var path = AppInfoProvider.ThirdPartyNoticesPath;
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogOpenFailed(logger, "ThirdPartyNotices.txt", ex);
            await ShowMessageAsync(
                Strings.GetString("License_Title"),
                Strings.GetString("License_OpenFailed")
                + "\n\n" + Format("OpenFailed_File", path)
                + "\n" + Format("OpenFailed_Detail", ex.Message));
        }
    }

    /// <summary>
    /// 「使い方」ボタンのクリックイベントを処理します。
    /// 表示言語の使い方ガイドを、既定のブラウザーで開きます。
    /// </summary>
    private async void UserGuideButton_Click(object sender, RoutedEventArgs e) =>
        await OpenPageAsync(AppInfoProvider.UserGuideUrl, "UserGuide_Title", "UserGuide_OpenFailed");

    /// <summary>
    /// 「リリースノート」ボタンのクリックイベントを処理します。
    /// 表示言語のリリースノートを、既定のブラウザーで開きます。
    /// </summary>
    private async void ReleaseNotesButton_Click(object sender, RoutedEventArgs e) =>
        await OpenPageAsync(AppInfoProvider.ReleaseNotesUrl, "ReleaseNotes_Title", "ReleaseNotes_OpenFailed");

    /// <summary>
    /// 「ほかのアプリ」ボタンのクリックイベントを処理します。
    /// 開発者のほかのアプリを紹介するページを、既定のブラウザーで開きます。
    /// </summary>
    private async void MoreAppsButton_Click(object sender, RoutedEventArgs e) =>
        await OpenPageAsync(AppInfoProvider.MoreAppsUrl, "MoreApps_Title", "MoreApps_OpenFailed");

    /// <summary>
    /// 「アプリを評価する」ボタンのクリックイベントを処理します。
    /// Microsoft Store の、このアプリの評価とレビューの画面を開きます。
    /// </summary>
    private async void RateAppButton_Click(object sender, RoutedEventArgs e) =>
        await OpenPageAsync(AppInfoProvider.StoreReviewUrl, "RateApp_Title", "RateApp_OpenFailed");

    /// <summary>
    /// ページを、既定のブラウザーか Microsoft Store アプリで開きます。開けなかったときは、メッセージを表示します。
    /// </summary>
    /// <param name="url">開くページの URL。AppInfoProvider が作ったものだけを渡します。</param>
    /// <param name="titleKey">メッセージのタイトル（ボタンの名前）のリソースの名前。</param>
    /// <param name="openFailedKey">開けなかったときのメッセージの 1 行目のリソースの名前。</param>
    private async Task OpenPageAsync(string url, string titleKey, string openFailedKey)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogOpenFailed(logger, url, ex);
            await ShowMessageAsync(
                Strings.GetString(titleKey),
                Strings.GetString(openFailedKey)
                + "\n\n" + Format("OpenFailed_Url", url)
                + "\n" + Format("OpenFailed_Detail", ex.Message));
        }
    }

    /// <summary>
    /// タイトルと本文を設定したダイアログを、OK ボタン付きで表示します。
    /// </summary>
    private async Task ShowMessageAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = MainWindow.DialogTheme(XamlRoot),
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
            CloseButtonText = Strings.GetString("Dialog_OK"),
            DefaultButton = ContentDialogButton.Close,
        };

        try
        {
            await DialogQueue.ShowAsync(dialog);
        }
        catch (Exception)
        {
            // ほかのダイアログを表示中などで表示できないときは、何もしない
        }
    }

    private void SetBusy(bool busy)
    {
        ExportButton.IsEnabled = !busy;
        ImportButton.IsEnabled = !busy;
        if (busy)
        {
            BackupInfoBar.IsOpen = false;
        }
    }

    private void ShowResult(InfoBarSeverity severity, string message)
    {
        BackupInfoBar.Severity = severity;
        BackupInfoBar.Message = message;
        BackupInfoBar.IsOpen = true;
    }

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Strings.GetString(key), args);

    // 個人情報やタスクの本文は記録しない（設計書 11 章）
    [LoggerMessage(Level = LogLevel.Warning, Message = "登録用の文字列をコピーできませんでした")]
    private static partial void LogCopyFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "エクスポートしました: リスト {ListCount} 件、タスク {TaskCount} 件")]
    private static partial void LogExported(ILogger logger, int listCount, int taskCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "インポートしました: リスト {ListCount} 件、タスク {TaskCount} 件")]
    private static partial void LogImported(ILogger logger, int listCount, int taskCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "バックアップとして読めないファイル: {Kind}")]
    private static partial void LogInvalid(ILogger logger, BackupErrorKind kind);

    // 例外の文には、利用者が選んだファイルのパスが入ることがあるので、型と HResult だけを残す
    [LoggerMessage(Level = LogLevel.Error, Message = "エクスポート・インポートに失敗しました: {ExceptionType} (HResult 0x{HResult:X8})")]
    private static partial void LogFailed(ILogger logger, string? exceptionType, int hResult);

    [LoggerMessage(Level = LogLevel.Information, Message = "表示の言語を変えるため、起動し直します: {Language}")]
    private static partial void LogRestarting(ILogger logger, string language);

    [LoggerMessage(Level = LogLevel.Warning, Message = "起動し直せませんでした: {Reason}")]
    private static partial void LogRestartFailed(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "起動し直す前の処理に失敗しました")]
    private static partial void LogRestartError(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "同期の設定を読み書きできませんでした")]
    private static partial void LogSyncSettingsFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "開けませんでした: {Target}")]
    private static partial void LogOpenFailed(ILogger logger, string target, Exception exception);
}
