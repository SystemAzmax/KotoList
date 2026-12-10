using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;

namespace KotoList.ViewModels;

/// <summary>
/// 設定画面（テーマ、起動時に表示するリスト、効果音。設計書 7.7）。変更はすぐ保存する。
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IAppSettings settings;
    private bool loadingChoices;

    public SettingsViewModel(IAppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
        Theme = settings.Theme;
        PlayCompletionSound = settings.PlayCompletionSound;
    }

    /// <summary>テーマ。画面への反映は UI 側で行う。</summary>
    [ObservableProperty]
    public partial AppTheme Theme { get; set; }

    /// <summary>タスクを完了したときに効果音を鳴らすか。</summary>
    [ObservableProperty]
    public partial bool PlayCompletionSound { get; set; }

    /// <summary>「起動時に表示するリスト」の選択肢（スマートリストとユーザーのリスト）。</summary>
    public ObservableCollection<NavItemViewModel> StartupChoices { get; } = [];

    /// <summary>起動時に表示するリスト。</summary>
    [ObservableProperty]
    public partial NavItemViewModel? StartupList { get; set; }

    /// <summary>
    /// 「起動時に表示するリスト」の選択肢を入れ直す（設定画面を開くたびに呼ぶ。リストが増減していることがあるため）。
    /// 設定のリストが見つからないときは、先頭（「今日の予定」）を選んだ状態にする。
    /// </summary>
    public void LoadStartupChoices(IEnumerable<NavItemViewModel> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);

        loadingChoices = true;
        try
        {
            StartupChoices.Clear();
            foreach (var choice in choices)
            {
                StartupChoices.Add(choice);
            }

            StartupList = StartupChoices.FirstOrDefault(c => c.Key == settings.StartupListKey)
                ?? StartupChoices.FirstOrDefault();
        }
        finally
        {
            loadingChoices = false;
        }
    }

    partial void OnThemeChanged(AppTheme value) => settings.Theme = value;

    partial void OnPlayCompletionSoundChanged(bool value) => settings.PlayCompletionSound = value;

    partial void OnStartupListChanged(NavItemViewModel? value)
    {
        // 選択肢を入れ直しているときと、選択が外れただけのときは保存しない
        if (!loadingChoices && value is not null)
        {
            settings.StartupListKey = value.Key;
        }
    }
}
