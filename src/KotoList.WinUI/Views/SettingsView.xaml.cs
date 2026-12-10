using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using KotoList.Core.Backup;
using KotoList.Core.Models;
using KotoList.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel;

namespace KotoList.WinUI.Views;

/// <summary>設定画面（テーマ、起動時に表示するリスト、効果音、バックアップ、バージョン情報。設計書 7.6、7.7）。</summary>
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
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    public SettingsViewModel ViewModel { get; }

    /// <summary>アプリ名とバージョン（例: 「ことリスト 0.1.0」）。</summary>
    public string AppNameAndVersion
    {
        get
        {
            var v = Package.Current.Id.Version;
            return $"{Strings.GetString("AppDisplayName")} {v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public string Copyright =>
        typeof(SettingsView).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? "";

    public static int ThemeIndex(AppTheme theme) => (int)theme;

    private void ThemeRadioButtons_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 並びは AppTheme の値と同じ（システム、ライト、ダーク）
        if (sender is RadioButtons { SelectedIndex: >= 0 } buttons && Enum.IsDefined((AppTheme)buttons.SelectedIndex))
        {
            ViewModel.Theme = (AppTheme)buttons.SelectedIndex;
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
}
