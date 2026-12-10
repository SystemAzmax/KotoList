using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.ApplicationModel.Resources;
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

        AppWindow.Title = new ResourceLoader().GetString("AppDisplayName");
        AppWindow.Resize(new SizeInt32(1200, 780));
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
