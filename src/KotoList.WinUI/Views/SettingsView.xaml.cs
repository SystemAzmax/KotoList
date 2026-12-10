using System.ComponentModel;
using System.Reflection;
using KotoList.Core.Models;
using KotoList.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.ApplicationModel;

namespace KotoList.WinUI.Views;

/// <summary>設定画面（テーマ、起動時に表示するリスト、効果音、バージョン情報。設計書 7.7）。</summary>
public sealed partial class SettingsView : UserControl
{
    public SettingsView()
    {
        ViewModel = App.Services.GetRequiredService<SettingsViewModel>();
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
            return $"{new ResourceLoader().GetString("AppDisplayName")} {v.Major}.{v.Minor}.{v.Build}";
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
}
