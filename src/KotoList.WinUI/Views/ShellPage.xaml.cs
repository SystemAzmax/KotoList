using System.ComponentModel;
using System.Globalization;
using KotoList.Core.Models;
using KotoList.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.System;

namespace KotoList.WinUI.Views;

/// <summary>
/// メイン画面（ナビゲーション、タスク一覧、詳細ペイン。設計書 8 章）。
/// </summary>
public sealed partial class ShellPage : Page
{
    private static readonly ResourceLoader Strings = new();

    private bool rebuildingNav;

    public ShellPage()
    {
        ViewModel = App.Services.GetRequiredService<MainViewModel>();
        InitializeComponent();

        ViewModel.Lists.CollectionChanged += (_, _) => RebuildNavItems();
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        Loaded += ShellPage_Loaded;
    }

    public MainViewModel ViewModel { get; }

    // ---- x:Bind で使う関数 ----

    public static string GetHeader(NavItemViewModel? nav, string? searchKeyword) =>
        searchKeyword is not null ? Format("SearchHeaderFormat", searchKeyword)
        : nav?.SmartList is { } kind ? SmartListName(kind)
        : nav?.Name ?? "";

    public static string CompletedHeader(int count) => Format("CompletedHeaderFormat", count);

    public static Visibility VisibleIfPositive(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public static string StarGlyph(bool important) => important ? "" : "";

    public static string ImportantLabel(bool important) => Strings.GetString(important ? "Important_Unmark" : "Important_Mark");

    public static string MyDayLabel(bool inMyDay) => Strings.GetString(inMyDay ? "MyDay_Remove" : "MyDay_Add");

    // ---- 初期化とナビゲーション ----

    private async void ShellPage_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= ShellPage_Loaded;
        await ViewModel.InitializeAsync(Strings.GetString("DefaultListName"));
        RebuildNavItems();
    }

    /// <summary>ナビゲーションの項目を作り直す（スマートリスト、区切り線、ユーザーのリスト）。</summary>
    private void RebuildNavItems()
    {
        rebuildingNav = true;
        try
        {
            NavView.MenuItems.Clear();
            foreach (var nav in ViewModel.SmartLists)
            {
                NavView.MenuItems.Add(CreateNavItem(nav, SmartListName(nav.SmartList!.Value), SmartListGlyph(nav.SmartList.Value)));
            }

            NavView.MenuItems.Add(new NavigationViewItemSeparator());

            foreach (var nav in ViewModel.Lists)
            {
                var item = CreateNavItem(nav, nav.Name, "");
                if (nav.List is { IsDefault: false })
                {
                    var delete = new MenuFlyoutItem { Text = Strings.GetString("DeleteListMenuItem"), Icon = new SymbolIcon(Symbol.Delete) };
                    delete.Click += async (_, _) => await ConfirmDeleteListAsync(nav);
                    item.ContextFlyout = new MenuFlyout { Items = { delete } };
                }

                NavView.MenuItems.Add(item);
            }

            SyncNavSelection();
        }
        finally
        {
            rebuildingNav = false;
        }
    }

    private static NavigationViewItem CreateNavItem(NavItemViewModel nav, string name, string glyph) => new()
    {
        Content = name,
        Tag = nav,
        Icon = new FontIcon { Glyph = glyph },
    };

    private void SyncNavSelection()
    {
        NavView.SelectedItem = NavView.MenuItems
            .OfType<NavigationViewItem>()
            .FirstOrDefault(i => ReferenceEquals(i.Tag, ViewModel.SelectedNavItem));
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (rebuildingNav)
        {
            return;
        }

        if (args.IsSettingsSelected)
        {
            // TODO(M3): 設定画面（テーマ、起動時に表示するリスト、効果音、エクスポート、バージョン情報）
            return;
        }

        if (args.SelectedItemContainer?.Tag is NavItemViewModel nav)
        {
            ViewModel.SelectedNavItem = nav;
        }
    }

    private async void NavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer?.Tag is "NewList")
        {
            await ShowNewListDialogAsync();
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.SelectedNavItem):
                rebuildingNav = true;
                try
                {
                    SyncNavSelection();
                }
                finally
                {
                    rebuildingNav = false;
                }

                // 完了済みのスマートリストでは、完了済みを最初から開いておく
                CompletedExpander.IsExpanded = ViewModel.SelectedNavItem?.SmartList == SmartListKind.Completed;
                break;

            case nameof(MainViewModel.SelectedTask) when ViewModel.SelectedTask is null:
                ActiveList.SelectedItem = null;
                CompletedList.SelectedItem = null;
                break;
        }
    }

    // ---- タスク一覧 ----

    private void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListView list || list.SelectedItem is not TaskItemViewModel task)
        {
            return;
        }

        // 未完了と完了済みの一覧で、選択は 1 つだけにする
        var other = ReferenceEquals(list, ActiveList) ? CompletedList : ActiveList;
        other.SelectedItem = null;
        ViewModel.SelectedTask = task;
    }

    private async void CompleteCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskItemViewModel task)
        {
            await ViewModel.ToggleCompletedCommand.ExecuteAsync(task);
        }
    }

    private async void ImportantButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskItemViewModel task)
        {
            await ViewModel.ToggleImportantCommand.ExecuteAsync(task);
        }
    }

    private async void NewTaskBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await ViewModel.AddTaskCommand.ExecuteAsync(null);
        }
    }

    private void FocusNewTask_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        NewTaskBox.Focus(FocusState.Keyboard);
        args.Handled = true;
    }

    private async void NewList_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ShowNewListDialogAsync();
    }

    // ---- 詳細ペイン ----

    private void CloseDetailButton_Click(object sender, RoutedEventArgs e) => ViewModel.SelectedTask = null;

    private async void MyDayButton_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.ToggleMyDayCommand.ExecuteAsync(ViewModel.SelectedTask);

    private async void DeleteTaskButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedTask is not { } task)
        {
            return;
        }

        var confirmed = await ConfirmAsync(
            Strings.GetString("DeleteTaskDialog_Title"),
            Format("DeleteTaskDialog_Content", task.Title));
        if (confirmed)
        {
            await ViewModel.DeleteTaskCommand.ExecuteAsync(task);
        }
    }

    // ---- ダイアログ ----

    private async Task ShowNewListDialogAsync()
    {
        var nameBox = new TextBox { PlaceholderText = Strings.GetString("NewListDialog_Placeholder") };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Strings.GetString("NewListDialog_Title"),
            Content = nameBox,
            PrimaryButtonText = Strings.GetString("Dialog_Create"),
            CloseButtonText = Strings.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.CreateListCommand.ExecuteAsync(nameBox.Text);
        }
    }

    private async Task ConfirmDeleteListAsync(NavItemViewModel nav)
    {
        var confirmed = await ConfirmAsync(
            Strings.GetString("DeleteListDialog_Title"),
            Format("DeleteListDialog_Content", nav.Name));
        if (confirmed)
        {
            ViewModel.SelectedNavItem = nav;
            await ViewModel.DeleteSelectedListCommand.ExecuteAsync(null);
        }
    }

    private async Task<bool> ConfirmAsync(string title, string content)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = content,
            PrimaryButtonText = Strings.GetString("Dialog_Delete"),
            CloseButtonText = Strings.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    // ---- 文字列 ----

    private static string SmartListName(SmartListKind kind) => Strings.GetString($"SmartList_{kind}");

    private static string SmartListGlyph(SmartListKind kind) => kind switch
    {
        SmartListKind.MyDay => "",
        SmartListKind.Important => "",
        SmartListKind.Planned => "",
        SmartListKind.All => "",
        SmartListKind.Completed => "",
        _ => "",
    };

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Strings.GetString(key), args);
}
