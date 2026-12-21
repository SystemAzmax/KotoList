using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using KotoList.Core.Backup;
using KotoList.Core.Models;
using KotoList.ViewModels;
using KotoList.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;

namespace KotoList.WinUI.Views;

/// <summary>設定画面（テーマ、表示の言語、起動時に表示するリスト、効果音、バックアップ、バージョン情報。設計書 7.6、7.7）。</summary>
public sealed partial class SettingsView : UserControl
{
    private static readonly ResourceLoader Strings = new();

    private readonly BackupService backup;
    private readonly ILogger<SettingsView> logger;

    public SettingsView()
    {
        ViewModel = App.Services.GetRequiredService<SettingsViewModel>();
        backup = App.Services.GetRequiredService<BackupService>();
        logger = App.Services.GetRequiredService<ILogger<SettingsView>>();
        InitializeComponent();

        // 「日本語」「English」は、どちらの言語の画面でもこの書き方で出す（XAML に日本語を直接書かないため、コードで入れる）
        LanguageJapaneseItem.Content = AppDisplayLanguage.JapaneseName;
        LanguageEnglishItem.Content = AppDisplayLanguage.EnglishName;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    public SettingsViewModel ViewModel { get; }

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
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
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
                await ShowMessageAsync(Strings.GetString("RestartDialog_Title"), Format("Restart_Failed", ex.Message));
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
            BackupFile file;
            await using (var stream = File.Create(picked.Path))
            {
                file = await backup.ExportAsync(stream);
            }

            LogExported(logger, file.ListCount, file.TaskCount);
            ShowResult(InfoBarSeverity.Success, Format("Backup_Exported", file.ListCount, file.TaskCount));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogFailed(logger, ex);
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
                LogFailed(logger, ex);
                ShowResult(InfoBarSeverity.Error, Strings.GetString("Backup_ReadFailed"));
                return;
            }

            if (!await ConfirmReplaceAsync(file))
            {
                return;
            }

            try
            {
                // 詳細ペインの編集中の内容が、置き換えたデータを上書きしないよう、先に保存して閉じる
                await window.CloseDetailAsync();
                await backup.RestoreAsync(file);
            }
            catch (Exception ex)
            {
                LogFailed(logger, ex);
                ShowResult(InfoBarSeverity.Error, Strings.GetString("Backup_ImportFailed"));
                return;
            }

            LogImported(logger, file.ListCount, file.TaskCount);
            await window.ReloadAllAsync();
            ShowResult(InfoBarSeverity.Success, Format("Backup_Imported", file.ListCount, file.TaskCount));
        }
        finally
        {
            SetBusy(false);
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
                    file.TaskCount),
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = Strings.GetString("Dialog_Replace"),
            CloseButtonText = Strings.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    // ---- アプリの情報（StoreReleaseKit の「アプリの情報」の 3 つのボタン） ----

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
    private async void UserGuideButton_Click(object sender, RoutedEventArgs e)
    {
        var url = AppInfoProvider.UserGuideUrl;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogOpenFailed(logger, url, ex);
            await ShowMessageAsync(
                Strings.GetString("UserGuide_Title"),
                Strings.GetString("UserGuide_OpenFailed")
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
            await dialog.ShowAsync();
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
    [LoggerMessage(Level = LogLevel.Information, Message = "エクスポートしました: リスト {ListCount} 件、タスク {TaskCount} 件")]
    private static partial void LogExported(ILogger logger, int listCount, int taskCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "インポートしました: リスト {ListCount} 件、タスク {TaskCount} 件")]
    private static partial void LogImported(ILogger logger, int listCount, int taskCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "バックアップとして読めないファイル: {Kind}")]
    private static partial void LogInvalid(ILogger logger, BackupErrorKind kind);

    [LoggerMessage(Level = LogLevel.Error, Message = "エクスポート・インポートに失敗しました")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "表示の言語を変えるため、起動し直します: {Language}")]
    private static partial void LogRestarting(ILogger logger, string language);

    [LoggerMessage(Level = LogLevel.Warning, Message = "起動し直せませんでした: {Reason}")]
    private static partial void LogRestartFailed(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "起動し直す前の処理に失敗しました")]
    private static partial void LogRestartError(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "開けませんでした: {Target}")]
    private static partial void LogOpenFailed(ILogger logger, string target, Exception exception);
}
