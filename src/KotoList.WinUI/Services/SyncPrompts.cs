using System.Globalization;
using KotoList.Core.Models;
using KotoList.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;

namespace KotoList.WinUI.Services;

/// <summary>
/// 同期で利用者に選んでもらうダイアログ（同期の形式 3.8 の始め方、3.9 の消された可能性があるもの、設計書 10.2 の購入）。
/// ダイアログを出せないとき（ほかのダイアログを表示中、ウィンドウが無いなど）は「あとで」とする。
/// </summary>
internal sealed class SyncPrompts : ISyncPrompts
{
    /// <summary>「消された可能性がある」もののうち、リストごとに書く数（これより多ければ「ほか N 件」とする）。</summary>
    private const int MaxGroupLines = 8;

    private static readonly ResourceLoader Strings = new();

    public async Task<SyncStartMode?> ChooseStartModeAsync(SyncStartPrompt prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var modes = new[] { SyncStartMode.Merge, SyncStartMode.UseRemote, SyncStartMode.UseLocal };
        var selectedIndex = 0;
        while (true)
        {
            var choices = new RadioButtons { SelectedIndex = selectedIndex };
            choices.Items.Add(new RadioButton { Content = Wrapped(Strings.GetString("SyncStart_Merge")) });
            choices.Items.Add(new RadioButton { Content = Wrapped(Strings.GetString("SyncStart_UseRemote")) });
            choices.Items.Add(new RadioButton { Content = Wrapped(Strings.GetString("SyncStart_UseLocal")) });
            var content = new StackPanel { Spacing = 12 };
            content.Children.Add(Wrapped(Format(
                "SyncStartDialog_MessageFormat",
                prompt.LocalListCount,
                prompt.LocalTaskCount,
                prompt.RemoteListCount,
                prompt.RemoteTaskCount)));
            content.Children.Add(choices);

            var result = await ShowAsync(
                Strings.GetString("SyncStartDialog_Title"),
                content,
                Strings.GetString("SyncStartDialog_Start"),
                secondaryButtonText: null,
                Strings.GetString("SyncDialog_Later"),
                ContentDialogButton.Primary);
            if (result != ContentDialogResult.Primary || choices.SelectedIndex < 0)
            {
                return null;
            }

            selectedIndex = choices.SelectedIndex;
            var mode = modes[selectedIndex];
            if (mode == SyncStartMode.Merge || await ConfirmDestructiveAsync(mode, prompt))
            {
                return mode;
            }

            // やめたら、合わせ方を選ぶところに戻る
        }
    }

    public async Task<SyncPendingDecision?> ChoosePendingDecisionAsync(SyncPendingSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var lines = new List<string> { Format("SyncPendingDialog_MessageFormat", summary.ListCount, summary.TaskCount), "" };
        foreach (var group in summary.Groups.Take(MaxGroupLines))
        {
            var name = string.IsNullOrEmpty(group.ListName) ? Strings.GetString("SyncPending_NoName") : group.ListName;
            lines.Add(Format(group.IsListPending ? "SyncPendingGroup_ListFormat" : "SyncPendingGroup_TasksFormat", name, group.TaskCount));
        }

        if (summary.Groups.Count > MaxGroupLines)
        {
            lines.Add(Format("SyncPending_MoreFormat", summary.Groups.Count - MaxGroupLines));
        }

        var result = await ShowAsync(
            Strings.GetString("SyncPendingDialog_Title"),
            new ScrollViewer { Content = Wrapped(string.Join("\n", lines)), MaxHeight = 320 },
            Strings.GetString("SyncPendingDialog_DeleteAll"),
            Strings.GetString("SyncPendingDialog_RestoreAll"),
            Strings.GetString("SyncDialog_Later"),
            ContentDialogButton.Close);
        return result switch
        {
            ContentDialogResult.Primary => SyncPendingDecision.DeleteAll,
            ContentDialogResult.Secondary => SyncPendingDecision.RestoreAll,
            _ => null,
        };
    }

    public async Task<bool> ConfirmPurchaseAsync()
    {
        var result = await ShowAsync(
            Strings.GetString("SyncPurchaseDialog_Title"),
            Wrapped(Strings.GetString("SyncPurchaseDialog_Message")),
            Strings.GetString("SyncPurchaseDialog_Buy"),
            secondaryButtonText: null,
            Strings.GetString("Dialog_Cancel"),
            ContentDialogButton.Primary);
        return result == ContentDialogResult.Primary;
    }

    /// <summary>どちらかのデータが消える合わせ方を、もう一度確かめる。</summary>
    private static async Task<bool> ConfirmDestructiveAsync(SyncStartMode mode, SyncStartPrompt prompt)
    {
        var useRemote = mode == SyncStartMode.UseRemote;
        var message = useRemote
            ? Format("SyncStartConfirm_UseRemoteMessageFormat", prompt.LocalListCount, prompt.LocalTaskCount)
            : Format("SyncStartConfirm_UseLocalMessageFormat", prompt.RemoteListCount, prompt.RemoteTaskCount);
        var result = await ShowAsync(
            Strings.GetString(useRemote ? "SyncStartConfirm_UseRemoteTitle" : "SyncStartConfirm_UseLocalTitle"),
            Wrapped(message),
            Strings.GetString("SyncStartConfirm_Continue"),
            secondaryButtonText: null,
            Strings.GetString("Dialog_Cancel"),
            ContentDialogButton.Close);
        return result == ContentDialogResult.Primary;
    }

    /// <summary>ダイアログを出す。出せないときは <see cref="ContentDialogResult.None"/>（「あとで」）。</summary>
    private static async Task<ContentDialogResult> ShowAsync(
        string title,
        object content,
        string primaryButtonText,
        string? secondaryButtonText,
        string closeButtonText,
        ContentDialogButton defaultButton)
    {
        if (App.MainWindow?.Content is not FrameworkElement { XamlRoot: { } xamlRoot })
        {
            return ContentDialogResult.None;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            RequestedTheme = MainWindow.DialogTheme(xamlRoot),
            Title = title,
            Content = content,
            PrimaryButtonText = primaryButtonText,
            CloseButtonText = closeButtonText,
            DefaultButton = defaultButton,
        };
        if (secondaryButtonText is not null)
        {
            dialog.SecondaryButtonText = secondaryButtonText;
        }

        try
        {
            return await DialogQueue.ShowAsync(dialog);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // ほかのダイアログを表示中などで出せない。次の機会にまた聞く
            return ContentDialogResult.None;
        }
    }

    private static TextBlock Wrapped(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Strings.GetString(key), args);
}
