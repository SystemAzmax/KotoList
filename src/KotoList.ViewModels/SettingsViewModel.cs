using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;

namespace KotoList.ViewModels;

/// <summary>
/// 設定画面（テーマ、表示の言語、起動時に表示するリスト、効果音。設計書 7.7）。変更はすぐ保存する。
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IAppSettings settings;
    private readonly Func<string?, string> resolveLanguage;

    /// <summary>起動したときに実際に画面に使った言語（実行中に Windows の言語が変わっても、これと比べる）。</summary>
    private readonly string startupResourceLanguage;
    private bool loadingChoices;

    public SettingsViewModel(IAppSettings settings)
        : this(settings, settings?.DisplayLanguage)
    {
    }

    /// <param name="settings">設定。</param>
    /// <param name="startupDisplayLanguage">起動したときに使った表示の言語（Windows に合わせたときは null）。</param>
    public SettingsViewModel(IAppSettings settings, string? startupDisplayLanguage)
        : this(settings, startupDisplayLanguage, AppDisplayLanguage.Normalize(startupDisplayLanguage) ?? "", language => AppDisplayLanguage.Normalize(language) ?? "")
    {
    }

    /// <param name="settings">設定。</param>
    /// <param name="startupDisplayLanguage">起動したときに使った表示の言語（Windows に合わせたときは null）。</param>
    /// <param name="startupResourceLanguage">起動したときに実際に画面に使った言語（ja-JP か en-US）。</param>
    /// <param name="resolveLanguage">
    /// 選んだ言語から、実際に画面に使う言語を出す（Windows に合わせるときは Windows の表示言語で決まる）。
    /// 再起動しても画面が変わらないときに、案内を出さないため。
    /// </param>
    public SettingsViewModel(
        IAppSettings settings,
        string? startupDisplayLanguage,
        string startupResourceLanguage,
        Func<string?, string> resolveLanguage)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(resolveLanguage);
        this.settings = settings;
        this.resolveLanguage = resolveLanguage;
        this.startupResourceLanguage = startupResourceLanguage;
        StartupDisplayLanguage = AppDisplayLanguage.Normalize(startupDisplayLanguage);
        Theme = settings.Theme;
        DisplayLanguage = settings.DisplayLanguage;
        PlayCompletionSound = settings.PlayCompletionSound;
        MoveCompletedTasksImmediately = settings.MoveCompletedTasksImmediately;
    }

    /// <summary>テーマ。画面への反映は UI 側で行う。</summary>
    [ObservableProperty]
    public partial AppTheme Theme { get; set; }

    /// <summary>起動したときに使った表示の言語（Windows に合わせたときは null）。</summary>
    public string? StartupDisplayLanguage { get; }

    /// <summary>表示の言語（Windows に合わせるときは null）。反映はアプリを起動し直したとき。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLanguageRestartRequired))]
    public partial string? DisplayLanguage { get; set; }

    /// <summary>選んだ表示の言語で実際に使う言語が、起動したときと違う（起動し直すと切り替わる）か。</summary>
    public bool IsLanguageRestartRequired => resolveLanguage(DisplayLanguage) != startupResourceLanguage;

    /// <summary>タスクを完了したときに効果音を鳴らすか。</summary>
    [ObservableProperty]
    public partial bool PlayCompletionSound { get; set; }

    /// <summary>チェックを入れたタスクを、すぐに完了済みに移すか。</summary>
    [ObservableProperty]
    public partial bool MoveCompletedTasksImmediately { get; set; }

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

    partial void OnDisplayLanguageChanged(string? value) => settings.DisplayLanguage = value;

    partial void OnPlayCompletionSoundChanged(bool value) => settings.PlayCompletionSound = value;

    partial void OnMoveCompletedTasksImmediatelyChanged(bool value) => settings.MoveCompletedTasksImmediately = value;

    partial void OnStartupListChanged(NavItemViewModel? value)
    {
        // 選択肢を入れ直しているときと、選択が外れただけのときは保存しない
        if (!loadingChoices && value is not null)
        {
            settings.StartupListKey = value.Key;
        }
    }
}
