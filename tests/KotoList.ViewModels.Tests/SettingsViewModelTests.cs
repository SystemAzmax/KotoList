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
