using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

public class SettingsViewModelTests
{
    private readonly IAppSettings settings = Substitute.For<IAppSettings>();
    private readonly TaskList workList = new() { Name = "仕事", SortKey = "W" };
    private readonly NavItemViewModel[] choices;

    public SettingsViewModelTests()
    {
        choices =
        [
            NavItemViewModel.ForSmartList(SmartListKind.MyDay),
            NavItemViewModel.ForSmartList(SmartListKind.Important),
            NavItemViewModel.ForList(workList),
        ];
    }

    [Fact]
    public void 保存してある設定を表示する()
    {
        settings.Theme.Returns(AppTheme.Dark);
        settings.PlayCompletionSound.Returns(true);

        var viewModel = new SettingsViewModel(settings);

        viewModel.Theme.ShouldBe(AppTheme.Dark);
        viewModel.PlayCompletionSound.ShouldBeTrue();
    }

    [Fact]
    public void テーマと効果音は変えたらすぐ保存する()
    {
        var viewModel = new SettingsViewModel(settings);

        viewModel.Theme = AppTheme.Light;
        viewModel.PlayCompletionSound = true;

        settings.Theme.ShouldBe(AppTheme.Light);
        settings.PlayCompletionSound.ShouldBeTrue();
    }

    [Fact]
    public void 表示の言語は変えたらすぐ保存し_起動時と違うときだけ再起動が必要になる()
    {
        settings.DisplayLanguage.Returns((string?)null);
        var viewModel = new SettingsViewModel(settings, startupDisplayLanguage: null);
        viewModel.IsLanguageRestartRequired.ShouldBeFalse();

        viewModel.DisplayLanguage = AppDisplayLanguage.English;

        settings.DisplayLanguage.ShouldBe(AppDisplayLanguage.English);
        viewModel.IsLanguageRestartRequired.ShouldBeTrue();

        // 元に戻したら、再起動は要らない
        viewModel.DisplayLanguage = null;
        viewModel.IsLanguageRestartRequired.ShouldBeFalse();
    }

    [Fact]
    public void 実際に使う言語が変わらないときは_再起動が必要と出さない()
    {
        // 日本語の Windows で「Windows の設定に合わせる」から「日本語」に変えたとき
        var viewModel = new SettingsViewModel(
            settings,
            startupDisplayLanguage: null,
            startupResourceLanguage: AppDisplayLanguage.Japanese,
            language => language ?? AppDisplayLanguage.Japanese);

        viewModel.DisplayLanguage = AppDisplayLanguage.Japanese;
        viewModel.IsLanguageRestartRequired.ShouldBeFalse();

        viewModel.DisplayLanguage = AppDisplayLanguage.English;
        viewModel.IsLanguageRestartRequired.ShouldBeTrue();
    }

    [Fact]
    public void 実行中にWindowsの言語が変わっても_起動したときの言語と比べる()
    {
        // 日本語で起動したあと、Windows の表示言語を英語に変えた
        var viewModel = new SettingsViewModel(
            settings,
            startupDisplayLanguage: null,
            startupResourceLanguage: AppDisplayLanguage.Japanese,
            language => language ?? AppDisplayLanguage.English);

        viewModel.DisplayLanguage = AppDisplayLanguage.Japanese;
        viewModel.IsLanguageRestartRequired.ShouldBeFalse();

        viewModel.DisplayLanguage = null;
        viewModel.IsLanguageRestartRequired.ShouldBeTrue();
    }

    [Fact]
    public void 起動時の言語の書き方が違っても_同じ言語なら再起動が必要と出さない()
    {
        settings.DisplayLanguage.Returns(AppDisplayLanguage.Japanese);

        var viewModel = new SettingsViewModel(settings, startupDisplayLanguage: " JA-jp ");

        viewModel.IsLanguageRestartRequired.ShouldBeFalse();
    }

    [Fact]
    public void 起動時と設定が違うまま開くと_再起動が必要と出す()
    {
        // 設定を変えたあと、起動し直さずに設定画面を開き直したとき
        settings.DisplayLanguage.Returns(AppDisplayLanguage.Japanese);

        var viewModel = new SettingsViewModel(settings, startupDisplayLanguage: AppDisplayLanguage.English);

        viewModel.DisplayLanguage.ShouldBe(AppDisplayLanguage.Japanese);
        viewModel.IsLanguageRestartRequired.ShouldBeTrue();
    }

    [Fact]
    public void LoadStartupChoices_設定のリストを選んだ状態にし_保存し直さない()
    {
        settings.StartupListKey.Returns(workList.Id.ToString("D"));
        var viewModel = new SettingsViewModel(settings);

        viewModel.LoadStartupChoices(choices);

        viewModel.StartupChoices.Count.ShouldBe(3);
        viewModel.StartupList.ShouldBe(choices[2]);
        settings.DidNotReceive().StartupListKey = Arg.Any<string?>();
    }

    [Fact]
    public void LoadStartupChoices_設定のリストが無ければ先頭を選ぶ()
    {
        settings.StartupListKey.Returns(Guid.NewGuid().ToString("D"));
        var viewModel = new SettingsViewModel(settings);

        viewModel.LoadStartupChoices(choices);

        viewModel.StartupList.ShouldBe(choices[0]);
    }

    [Fact]
    public void StartupList_選んだリストのキーを保存し_選択が外れただけなら保存しない()
    {
        var viewModel = new SettingsViewModel(settings);
        viewModel.LoadStartupChoices(choices);

        viewModel.StartupList = choices[1];
        settings.Received(1).StartupListKey = "Important";

        settings.ClearReceivedCalls();
        viewModel.StartupList = null;
        settings.DidNotReceive().StartupListKey = Arg.Any<string?>();
    }
}
