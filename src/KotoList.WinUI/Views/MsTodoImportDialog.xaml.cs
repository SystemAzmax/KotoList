using System.ComponentModel;
using System.Globalization;
using KotoList.Core.Import;
using KotoList.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;

namespace KotoList.WinUI.Views;

/// <summary>Microsoft To Do からの取り込みのダイアログ（設計書 9.3）。</summary>
public sealed partial class MsTodoImportDialog : ContentDialog
{
    private static readonly ResourceLoader Strings = new();

    public MsTodoImportDialog()
    {
        ViewModel = App.Services.GetRequiredService<MsTodoImportViewModel>();
        InitializeComponent();

        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        ViewModel.ImportCommand.CanExecuteChanged += (_, _) => UpdateButtons();
        PrimaryButtonClick += OnPrimaryButtonClick;
        CloseButtonClick += OnCloseButtonClick;
        Closing += OnClosing;
        UpdateStage();
    }

    public MsTodoImportViewModel ViewModel { get; }

    // ---- x:Bind で使う関数 ----

    public static string LoadingText(int loadedCount) => Format("MsTodo_LoadingFormat", loadedCount);

    public static string ListLabel(string name, int openTaskCount, bool isDefault) =>
        Format(isDefault ? "MsTodo_DefaultListFormat" : "MsTodo_ListFormat", name, openTaskCount);

    public static string AlreadyImportedText(int count) => Format("MsTodo_AlreadyImportedFormat", count);

    public static string SummaryText(int openCount, bool includeCompleted) =>
        Format(includeCompleted ? "MsTodo_SummaryWithCompletedFormat" : "MsTodo_SummaryFormat", openCount);

    public static string ImportingText(string listName, int processed, int total, bool isLoading, int loadedCount) =>
        isLoading ? Format("MsTodo_LoadingCompletedFormat", loadedCount)
        : listName.Length == 0 ? Format("MsTodo_ImportingNoList", processed, total)
        : Format("MsTodo_ImportingFormat", listName, processed, total);

    public static double Percent(int processed, int total) => total == 0 ? 0 : 100.0 * processed / total;

    public static string ResultText(ImportResult? result)
    {
        if (result is null)
        {
            return "";
        }

        var text = Format("MsTodo_CompletedFormat", result.ImportedTaskCount, result.ImportedListCount);
        if (result.SkippedTaskCount > 0)
        {
            text += Environment.NewLine + Format("MsTodo_SkippedFormat", result.SkippedTaskCount);
        }

        if (result.Warnings.Count > 0)
        {
            text += Environment.NewLine + Strings.GetString("MsTodo_WarningsHeader");
        }

        return text;
    }

    public static IList<string> WarningLines(ImportResult? result) =>
        result?.Warnings.Select(w => Format($"MsTodo_Warning_{w.Kind}", w.TaskTitle ?? "")).ToList() ?? [];

    public static string ErrorText(ImportErrorKind? kind) =>
        Strings.GetString(kind is { } k ? $"MsTodo_Error_{k}" : "MsTodo_Error_Unexpected");

    // ---- 段階ごとの表示 ----

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MsTodoImportViewModel.Stage))
        {
            UpdateStage();
        }
    }

    private void UpdateStage()
    {
        var stage = ViewModel.Stage;
        ReadyPanel.Visibility = Show(stage == ImportStage.Ready);
        LoadingPanel.Visibility = Show(stage == ImportStage.Loading);
        ChoosingPanel.Visibility = Show(stage == ImportStage.Choosing);
        ImportingPanel.Visibility = Show(stage == ImportStage.Importing);
        CompletedPanel.Visibility = Show(stage == ImportStage.Completed);
        CanceledPanel.Visibility = Show(stage == ImportStage.Canceled);
        FailedPanel.Visibility = Show(stage == ImportStage.Failed);
        FailedPanel.Text = stage == ImportStage.Failed ? ErrorText(ViewModel.ErrorKind) : "";

        PrimaryButtonText = stage switch
        {
            ImportStage.Ready => Strings.GetString("MsTodo_SignInButton"),
            ImportStage.Choosing => Strings.GetString("MsTodo_ImportButton"),
            ImportStage.Failed => Strings.GetString("MsTodo_RetryButton"),
            _ => "",
        };
        CloseButtonText = stage switch
        {
            ImportStage.Importing => Strings.GetString("MsTodo_StopButton"),
            ImportStage.Completed or ImportStage.Canceled or ImportStage.Failed => Strings.GetString("Dialog_Close"),
            _ => Strings.GetString("Dialog_Cancel"),
        };
        UpdateButtons();
    }

    private void UpdateButtons() =>
        IsPrimaryButtonEnabled = ViewModel.Stage != ImportStage.Choosing || ViewModel.ImportCommand.CanExecute(null);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    // ---- ボタン ----

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // 次の段階に進むだけなので、ダイアログは閉じない
        args.Cancel = true;
        switch (ViewModel.Stage)
        {
            case ImportStage.Ready:
            case ImportStage.Failed:
                ViewModel.LoadPreviewCommand.Execute(null);
                break;

            case ImportStage.Choosing:
                ViewModel.ImportCommand.Execute(null);
                break;
        }
    }

    private void OnCloseButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // 取り込み中の「中止」は、中止し終わるまで閉じない（中止したことを表示する）
        if (ViewModel.Stage == ImportStage.Importing)
        {
            args.Cancel = true;
            ViewModel.ImportCancelCommand.Execute(null);
        }
    }

    private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        switch (ViewModel.Stage)
        {
            case ImportStage.Importing:
                // Esc キーなどで閉じようとしたときも、まず中止する
                args.Cancel = true;
                ViewModel.ImportCancelCommand.Execute(null);
                break;

            case ImportStage.Loading:
                ViewModel.LoadPreviewCancelCommand.Execute(null);
                break;
        }
    }

    private void SkipDuplicates_Checked(object sender, RoutedEventArgs e) => ViewModel.OverwriteDuplicates = false;

    private void OverwriteDuplicates_Checked(object sender, RoutedEventArgs e) => ViewModel.OverwriteDuplicates = true;

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Strings.GetString(key), args);
}
