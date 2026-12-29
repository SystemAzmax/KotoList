using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KotoList.ViewModels;

/// <summary>設定画面の「AI 連携」に出す、書くツールの状態。</summary>
public enum AiToolsStatus
{
    /// <summary>確かめている。</summary>
    Checking,

    /// <summary>使える。</summary>
    Licensed,

    /// <summary>購入していない。</summary>
    NotLicensed,

    /// <summary>確かめられなかった。</summary>
    Unknown,

    /// <summary>購入できなかった。</summary>
    PurchaseFailed,
}

/// <summary>設定画面の「AI 連携」（設計メモ 6 章）。書くツールを使えるかの確認と購入。</summary>
public sealed partial class AiToolsViewModel : ObservableObject
{
    private readonly IAiToolsEntitlement entitlement;
    private readonly ILogger log;

    public AiToolsViewModel(IAiToolsEntitlement entitlement, ILogger<AiToolsViewModel>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(entitlement);
        this.entitlement = entitlement;
        log = logger ?? NullLogger<AiToolsViewModel>.Instance;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanBuy))]
    public partial AiToolsStatus Status { get; private set; } = AiToolsStatus.Checking;

    /// <summary>購入のボタンを出すか。確かめられなかったときも出す（買ってあれば、ストアが「購入済み」と答える）。</summary>
    public bool CanBuy => Status is AiToolsStatus.NotLicensed or AiToolsStatus.Unknown or AiToolsStatus.PurchaseFailed;

    /// <summary>書くツールを使えるかを確かめ直す（設定画面を開いたとき）。購入の途中なら何もしない。</summary>
    public async Task RefreshAsync()
    {
        if (PurchaseCommand.IsRunning)
        {
            return;
        }

        var status = await GetStatusAsync();

        // 確かめている間に購入を始めたら、購入の結果のほうを出す
        if (!PurchaseCommand.IsRunning)
        {
            Status = status;
        }
    }

    /// <summary>ストアの購入の画面を出す。</summary>
    [RelayCommand]
    private async Task PurchaseAsync()
    {
        AiToolsPurchaseResult result;
        try
        {
            result = await entitlement.PurchaseAsync();
        }
        catch (Exception ex)
        {
            LogPurchaseError(log, ex);
            result = AiToolsPurchaseResult.Failed;
        }

        LogPurchased(log, result);
        Status = result switch
        {
            AiToolsPurchaseResult.Succeeded or AiToolsPurchaseResult.AlreadyPurchased => AiToolsStatus.Licensed,
            AiToolsPurchaseResult.Canceled => await GetStatusAsync(),
            _ => AiToolsStatus.PurchaseFailed,
        };
    }

    private async Task<AiToolsStatus> GetStatusAsync()
    {
        try
        {
            return await entitlement.GetLicenseAsync() switch
            {
                AiToolsLicenseState.Licensed => AiToolsStatus.Licensed,
                AiToolsLicenseState.NotLicensed => AiToolsStatus.NotLicensed,
                _ => AiToolsStatus.Unknown,
            };
        }
        catch (Exception ex)
        {
            LogCheckFailed(log, ex);
            return AiToolsStatus.Unknown;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "AI 連携の購入の結果: {Result}")]
    private static partial void LogPurchased(ILogger logger, AiToolsPurchaseResult result);

    [LoggerMessage(Level = LogLevel.Error, Message = "AI 連携を購入できませんでした")]
    private static partial void LogPurchaseError(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "AI 連携を使えるか確かめられませんでした")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}
