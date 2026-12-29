using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

public class AiToolsViewModelTests
{
    private readonly IAiToolsEntitlement entitlement = Substitute.For<IAiToolsEntitlement>();
    private readonly AiToolsViewModel viewModel;

    public AiToolsViewModelTests() => viewModel = new(entitlement);

    [Theory]
    [InlineData(AiToolsLicenseState.Licensed, AiToolsStatus.Licensed, false)]
    [InlineData(AiToolsLicenseState.NotLicensed, AiToolsStatus.NotLicensed, true)]
    [InlineData(AiToolsLicenseState.Unknown, AiToolsStatus.Unknown, true)]
    public async Task 確かめた状態を出し_使えるとき以外は購入のボタンを出す(AiToolsLicenseState state, AiToolsStatus status, bool canBuy)
    {
        viewModel.Status.ShouldBe(AiToolsStatus.Checking);
        viewModel.CanBuy.ShouldBeFalse();
        entitlement.GetLicenseAsync().Returns(state);

        await viewModel.RefreshAsync();

        viewModel.Status.ShouldBe(status);
        viewModel.CanBuy.ShouldBe(canBuy);
    }

    [Fact]
    public async Task 確かめるときの例外は_確かめられなかったとする()
    {
        entitlement.GetLicenseAsync().Returns<AiToolsLicenseState>(_ => throw new InvalidOperationException("ストア"));

        await viewModel.RefreshAsync();

        viewModel.Status.ShouldBe(AiToolsStatus.Unknown);
    }

    [Theory]
    [InlineData(AiToolsPurchaseResult.Succeeded, AiToolsStatus.Licensed)]
    [InlineData(AiToolsPurchaseResult.AlreadyPurchased, AiToolsStatus.Licensed)]
    [InlineData(AiToolsPurchaseResult.Canceled, AiToolsStatus.NotLicensed)]
    [InlineData(AiToolsPurchaseResult.Failed, AiToolsStatus.PurchaseFailed)]
    public async Task 購入の結果を状態に出す(AiToolsPurchaseResult result, AiToolsStatus status)
    {
        entitlement.GetLicenseAsync().Returns(AiToolsLicenseState.NotLicensed);
        entitlement.PurchaseAsync().Returns(result);

        await viewModel.PurchaseCommand.ExecuteAsync(null);

        viewModel.Status.ShouldBe(status);
    }

    [Fact]
    public async Task 購入で例外が出ても_購入できなかったとして続けられる()
    {
        entitlement.PurchaseAsync().Returns<AiToolsPurchaseResult>(_ => throw new InvalidOperationException("ストア"));

        await viewModel.PurchaseCommand.ExecuteAsync(null);

        viewModel.Status.ShouldBe(AiToolsStatus.PurchaseFailed);
        viewModel.CanBuy.ShouldBeTrue();
    }

    [Fact]
    public async Task 確かめている間に購入を始めたら_購入の結果を残す()
    {
        var checking = new TaskCompletionSource<AiToolsLicenseState>();
        var buying = new TaskCompletionSource<AiToolsPurchaseResult>();
        entitlement.GetLicenseAsync().Returns(checking.Task);
        entitlement.PurchaseAsync().Returns(buying.Task);

        var refresh = viewModel.RefreshAsync();
        var purchase = viewModel.PurchaseCommand.ExecuteAsync(null);
        checking.SetResult(AiToolsLicenseState.NotLicensed);
        await refresh;
        buying.SetResult(AiToolsPurchaseResult.Succeeded);
        await purchase;

        viewModel.Status.ShouldBe(AiToolsStatus.Licensed);
    }
}
