using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KotoList.ViewModels;

/// <summary>同期の状態（設定画面に出す。文は UI 側で決める）。</summary>
public enum SyncStatus
{
    /// <summary>同期をオンにしていない。</summary>
    Off,

    /// <summary>オンにしているが、まだ同期していない。</summary>
    Ready,

    /// <summary>同期している。</summary>
    Syncing,

    /// <summary>同期した。</summary>
    Synced,

    /// <summary>OneDrive が無い。OneDrive を入れてサインインするよう案内する。</summary>
    OneDriveNotFound,

    /// <summary>iCloud Drive が無い。iCloud for Windows を入れてサインインするよう案内する。</summary>
    ICloudDriveNotFound,

    /// <summary>iCloud Drive にことリストのフォルダーが無い。先に Apple 版で同期をオンにするよう案内する。</summary>
    ICloudFolderNotFound,

    /// <summary>同期フォルダーの形式が新しい。アプリの更新を求める。</summary>
    NeedsAppUpdate,

    /// <summary>同期フォルダーがほかのアプリのもの。</summary>
    NotKotoListFolder,

    /// <summary>はじめての同期の合わせ方を「あとで」にした。「今すぐ同期」でまた聞く。</summary>
    StartPostponed,

    /// <summary>失敗した。次の同期でまたやる。</summary>
    Failed,

    /// <summary>同期のアドオンを購入できなかった（ストアにつながらないなど）。同期はオフのまま。</summary>
    PurchaseFailed,

    /// <summary>同期のアドオンのライセンスが無くなった（返金など）ので、同期を止めた。データとファイルは残す。</summary>
    LicenseLost,
}

/// <summary>同期で利用者に選んでもらうこと（実装は UI 側のダイアログ）。</summary>
public interface ISyncPrompts
{
    /// <summary>はじめての同期の合わせ方を選んでもらう（同期の形式 3.8）。どちらかのデータが消える合わせ方は、もう一度確かめる。</summary>
    /// <returns>選んだ合わせ方。「あとで」なら null。</returns>
    Task<SyncStartMode?> ChooseStartModeAsync(SyncStartPrompt prompt);

    /// <summary>「ほかの端末で消された可能性がある」ものをどうするか選んでもらう（同期の形式 3.9）。</summary>
    /// <returns>選んだこと。「あとで」なら null。</returns>
    Task<SyncPendingDecision?> ChoosePendingDecisionAsync(SyncPendingSummary summary);

    /// <summary>同期のアドオンを購入するか聞く（同期をオンにしようとして、まだ購入していないとき。設計書 10.2）。</summary>
    /// <returns>「購入」を選んだら true。</returns>
    Task<bool> ConfirmPurchaseAsync();
}

/// <summary>
/// 同期のきっかけと状態（同期の形式 4 章。設定画面の「同期」の項目）。アプリに 1 つだけ作る。
/// 起動したとき、ウィンドウが前面に戻ったとき、変えてから 2 秒後、前面にいる間 1 分ごと、「今すぐ同期」で同期する。
/// 同期は同時に 1 つだけで、途中で求められたら、終わってからもう一度行う。
/// </summary>
/// <remarks>UI のスレッドで使う（作ったスレッドの同期コンテキストで、変更の知らせを受け取る）。</remarks>
public sealed partial class SyncViewModel : ObservableObject
{
    /// <summary>変えてから同期するまで待つ時間（続けて変えたときに、まとめて書くため）。</summary>
    public static readonly TimeSpan DebounceDelay = TimeSpan.FromSeconds(2);

    /// <summary>前面にいる間に同期する間隔（ほかの端末の変更を読むため）。</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly ISyncService sync;
    private readonly IEntitlementService entitlement;
    private readonly ISyncPrompts prompts;
    private readonly TimeProvider time;
    private readonly ILogger log;
    private readonly SynchronizationContext? context;

    private bool loading;

    /// <summary>同期先を変えるたびに増やす番号。</summary>
    private int targetVersion;

    /// <summary>変え終わった同期先の番号（<see cref="targetVersion"/> と違う間は、同期先を変えている途中）。</summary>
    private int settledTargetVersion;
    private bool launched;

    /// <summary>起動したときに同期の設定を読めなかったか（前面に戻ったときに、もう一度試す）。</summary>
    private bool launchFailed;

    /// <summary>「失敗」の表示が、同期の設定を読めなかったためのものか（読めたら表示を戻す）。</summary>
    private bool settingsUnreadable;
    private Task? loop;
    private int suspended;
    private bool requestedWhileRunning;
    private bool asksAboutPendingInNextRun;
    private bool startPostponed;
    private bool pendingPostponed;
    private bool receivingExternalChange;
    private bool externalChangedAgain;
    private CancellationTokenSource? debounce;
    private CancellationTokenSource? interval;

    public SyncViewModel(
        ISyncService sync,
        IEntitlementService entitlement,
        TaskService taskService,
        ISyncPrompts prompts,
        TimeProvider time,
        ILogger<SyncViewModel>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(sync);
        ArgumentNullException.ThrowIfNull(entitlement);
        ArgumentNullException.ThrowIfNull(taskService);
        ArgumentNullException.ThrowIfNull(prompts);
        ArgumentNullException.ThrowIfNull(time);
        this.sync = sync;
        this.entitlement = entitlement;
        this.prompts = prompts;
        this.time = time;
        log = logger ?? NullLogger<SyncViewModel>.Instance;
        context = SynchronizationContext.Current;
        taskService.DataChanged += TaskService_DataChanged;
    }

    /// <summary>
    /// 同期先。変えると、その同期先とはじめての同期として始める。<see cref="SyncTarget.Off"/> にすると同期をやめる。
    /// どちらも、端末の中のデータと、前の同期先のファイルは残す。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnabled))]
    [NotifyPropertyChangedFor(nameof(ShowsLastSyncedAt))]
    [NotifyCanExecuteChangedFor(nameof(SyncNowCommand))]
    public partial SyncTarget Target { get; set; }

    /// <summary>同期をオンにしているか。</summary>
    public bool IsEnabled => Target != SyncTarget.Off;

    /// <summary>同期先を変えている途中か。</summary>
    private bool IsChangingTarget => settledTargetVersion != targetVersion;

    /// <summary>同期の状態。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSyncing))]
    [NotifyCanExecuteChangedFor(nameof(SyncNowCommand))]
    public partial SyncStatus Status { get; private set; }

    /// <summary>同期しているか。</summary>
    public bool IsSyncing => Status == SyncStatus.Syncing;

    /// <summary>最後に同期した日時。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLastSyncedAt))]
    public partial DateTimeOffset? LastSyncedAt { get; private set; }

    /// <summary>
    /// 最後に同期した日時を出すか（オンにしていて、同期したことがあるとき）。
    /// x:Bind の関数は、値が null に変わったときに呼ばれず前の表示が残るので、出すかどうかは bool で知らせる。
    /// </summary>
    public bool ShowsLastSyncedAt => IsEnabled && LastSyncedAt is not null;

    /// <summary>最後の同期で読めなかったファイルの数。</summary>
    [ObservableProperty]
    public partial int UnreadableFileCount { get; private set; }

    /// <summary>同期フォルダーの場所。同期していない、または同期先のフォルダーが無ければ null。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolderPath))]
    public partial string? FolderPath { get; private set; }

    /// <summary>同期フォルダーの場所を出すか（bool にする理由は <see cref="ShowsLastSyncedAt"/> と同じ）。</summary>
    public bool HasFolderPath => FolderPath is not null;

    /// <summary>同期の前に行うこと（詳細ペインで編集中の内容を保存する。同期の形式 3.10）。</summary>
    public Func<Task>? BeforeSync { get; set; }

    /// <summary>同期で端末の中のデータが変わったときに行うこと（一覧と詳細ペインを読み込み直す。同期の形式 3.10）。</summary>
    public Func<Task>? AfterDataReceived { get; set; }

    /// <summary>別のプロセス（MCP サーバー）が端末の中のデータを変えたときに行うこと（一覧と詳細ペインを読み込み直す）。</summary>
    public Func<Task>? AfterExternalChange { get; set; }

    /// <summary>
    /// 起動して、画面のリストを読み込んだあとに呼ぶ。同期の設定を読み、同期する。
    /// これより前のきっかけ（ウィンドウが前面に来たときなど）では同期しない。
    /// </summary>
    public async Task OnLaunchedAsync()
    {
        launchFailed = false;
        try
        {
            await ReadSettingsAsync();
        }
        catch (Exception ex)
        {
            // 同期の状態を読めなくても、端末の中のデータでそのまま使える
            LogFailed(log, ex);
            Status = SyncStatus.Failed;
            settingsUnreadable = true;
            launchFailed = true;
            return;
        }

        await StartAsync();
    }

    /// <summary>同期の設定を読めたあとに、同期を始める。</summary>
    private async Task StartAsync()
    {
        launched = true;

        // 返金などでライセンスが無くなっていたら、同期を止める。確かめられないときは止めない（設計書 10.2）
        if (IsEnabled && await GetLicenseAsync() == SyncLicenseState.NotLicensed)
        {
            await StopForLostLicenseAsync();
            return;
        }

        await SyncAsync(isUserRequest: false, asksAboutPending: true);
    }

    /// <summary>
    /// 同期の設定を読み直す（設定画面を開いたとき）。起動したときに読めていなければ、読めたあとに同期も始める（終わるのは待たない）。
    /// </summary>
    public async Task LoadSettingsAsync()
    {
        var starts = launchFailed;
        launchFailed = false;
        try
        {
            await ReadSettingsAsync();
        }
        catch when (starts)
        {
            launchFailed = true;
            throw;
        }

        if (starts)
        {
            _ = StartAsync();
        }
    }

    private async Task ReadSettingsAsync()
    {
        var version = targetVersion;
        var settings = await sync.GetSettingsAsync();
        if (IsChangingTarget || version != targetVersion)
        {
            // 利用者が同期先を変えている途中。変える前の設定で、選んだものを元に戻さない
            return;
        }

        SetTargetWithoutSync(settings.Target);

        FolderPath = settings.FolderPath;
        LastSyncedAt = settings.LastSyncedAt;
        if (settingsUnreadable || Status is SyncStatus.Off or SyncStatus.Ready)
        {
            settingsUnreadable = false;
            Status = settings.IsEnabled ? SyncStatus.Ready : SyncStatus.Off;
        }
    }

    /// <summary>ウィンドウが前面に来たとき。同期し、前面にいる間は決まった間隔で同期する。</summary>
    public void OnActivated()
    {
        if (interval is null)
        {
            interval = new CancellationTokenSource();
            _ = RunIntervalAsync(interval.Token);
        }

        if (launched)
        {
            // 「消された可能性がある」ものを「あとで」にしたあとは、前面に戻るたびには聞かない（起動したときと「今すぐ同期」で聞く）
            _ = SyncAsync(isUserRequest: false, asksAboutPending: !pendingPostponed);
        }
        else if (launchFailed)
        {
            _ = OnLaunchedAsync();
        }
    }

    /// <summary>ウィンドウが前面でなくなったとき。決まった間隔の同期をやめる。</summary>
    public void OnDeactivated()
    {
        interval?.Cancel();
        interval = null;
    }

    /// <summary>少し待ってから同期するよう予約する（変えたとき）。待っている間にまた呼ばれたら、そこから待ち直す。</summary>
    public void RequestSync()
    {
        if (!IsEnabled || !launched)
        {
            return;
        }

        debounce?.Cancel();
        debounce = new CancellationTokenSource();
        _ = SyncAfterDelayAsync(debounce.Token);
    }

    /// <summary>
    /// 別のプロセス（MCP サーバー）が端末の中のデータを変えたと知らされたとき。編集中の内容を保存し、画面を読み込み直して、
    /// 自分で変えたときと同じように同期を予約する。同期をオンにしていなくても、画面は読み込み直す。
    /// </summary>
    /// <remarks>読み込み直している途中でまた知らされたら、終わってからもう一度読み込み直す。</remarks>
    public async Task OnExternalDataChangedAsync()
    {
        externalChangedAgain = true;
        if (receivingExternalChange)
        {
            return;
        }

        receivingExternalChange = true;
        try
        {
            while (externalChangedAgain)
            {
                externalChangedAgain = false;

                // 同期で受け取った変更の反映と重ならないよう、同期が終わるのを待つ
                if (loop is { IsCompleted: false } running)
                {
                    await running;
                }

                if (BeforeSync is { } save)
                {
                    await save();
                }

                if (AfterExternalChange is { } reload)
                {
                    await reload();
                }
            }
        }
        catch (Exception ex)
        {
            // 読み込み直せなくても、データベースには保存されている。次に読み込み直したときに反映される
            LogExternalChangeFailed(log, ex);
        }
        finally
        {
            receivingExternalChange = false;
        }

        RequestSync();
    }

    /// <summary>
    /// バックアップを読み込む（すべて置き換える）前に呼ぶ。同期の途中なら終わるのを待ち、
    /// <see cref="EndBackupRestoreAsync"/> を呼ぶまで同期しない（読み込みと同期が重ならないようにし、
    /// 読み込んだあとの最初の同期を必ず「この端末のデータを使う」にするため。同期の形式 3.8）。
    /// </summary>
    public async Task BeginBackupRestoreAsync()
    {
        suspended++;
        debounce?.Cancel();
        if (loop is { IsCompleted: false } running)
        {
            await running;
        }
    }

    /// <summary>
    /// バックアップの読み込みが終わったら呼ぶ。読み込めたときは、次の同期を「この端末のデータを使う」として行い、すぐ同期する（同期の形式 3.8）。
    /// 読み込めなかった（やめた）ときは、同期を元どおりにするだけにする。
    /// </summary>
    public async Task EndBackupRestoreAsync(bool restored)
    {
        try
        {
            if (restored && IsEnabled)
            {
                await sync.UseLocalDataOnNextSyncAsync();
            }
        }
        finally
        {
            suspended = Math.Max(0, suspended - 1);
        }

        if (restored)
        {
            await SyncAsync(isUserRequest: false, asksAboutPending: false);
        }
    }

    /// <summary>
    /// すぐ同期する（To Do から取り込む前と後。取り込む前に同期を済ませ、重複の確かめを同期したデータで行うため。同期の形式 3.7）。
    /// 「消された可能性がある」ものは聞かない。同期の途中なら、その同期と続けて行う同期が終わるまで待つ。
    /// </summary>
    public Task SyncInBackgroundAsync() => SyncAsync(isUserRequest: false, asksAboutPending: false);

    /// <summary>「今すぐ同期」。</summary>
    [RelayCommand(CanExecute = nameof(CanSyncNow))]
    private Task SyncNowAsync() => SyncAsync(isUserRequest: true, asksAboutPending: true);

    private bool CanSyncNow() => IsEnabled && Status != SyncStatus.Syncing;

    partial void OnTargetChanged(SyncTarget value)
    {
        if (!loading)
        {
            _ = ChangeTargetAsync(value);
        }
    }

    /// <summary>
    /// 同期先を変える。続けて変えたときは、最後に選んだものだけを使う。
    /// 変え終わるまで同期は始めない（前の同期先と合わせてしまわないため）。
    /// </summary>
    private async Task ChangeTargetAsync(SyncTarget target)
    {
        var version = ++targetVersion;
        try
        {
            debounce?.Cancel();
            if (target == SyncTarget.Off)
            {
                await sync.DisableAsync();
                if (version == targetVersion)
                {
                    Status = SyncStatus.Off;
                    UnreadableFileCount = 0;
                    FolderPath = null;
                }

                return;
            }

            if (!await EnsureLicenseAsync())
            {
                if (version == targetVersion)
                {
                    await sync.DisableAsync();
                    SetTargetWithoutSync(SyncTarget.Off);
                    FolderPath = null;
                }

                return;
            }

            // 前の同期先との同期が終わるのを待つ
            if (loop is { IsCompleted: false } running)
            {
                await running;
            }

            if (version != targetVersion)
            {
                return;
            }

            await sync.EnableAsync(target);
            var settings = await sync.GetSettingsAsync();
            if (version != targetVersion)
            {
                return;
            }

            startPostponed = false;
            pendingPostponed = false;
            UnreadableFileCount = 0;
            FolderPath = settings.FolderPath;
            LastSyncedAt = settings.LastSyncedAt;
            Status = SyncStatus.Ready;
            settingsUnreadable = false;
            if (launchFailed)
            {
                // 起動したときは読めなかったが、ここで読めた
                launchFailed = false;
                launched = true;
            }
        }
        catch (Exception ex)
        {
            LogFailed(log, ex);
            if (version == targetVersion)
            {
                Status = SyncStatus.Failed;
            }

            return;
        }
        finally
        {
            if (version == targetVersion)
            {
                settledTargetVersion = version;
            }
        }

        await SyncAsync(isUserRequest: true, asksAboutPending: true);
    }

    /// <summary>
    /// 同期のアドオンを購入しているか確かめ、していなければ購入するか聞いて、購入の画面を出す。
    /// </summary>
    /// <returns>購入していて、同期をオンにしてよければ true。</returns>
    private async Task<bool> EnsureLicenseAsync()
    {
        // 確かめられなかったときも、購入の画面に進む（買ってあれば、ストアが「購入済み」と答える）
        if (await GetLicenseAsync() == SyncLicenseState.Licensed)
        {
            return true;
        }

        if (!await prompts.ConfirmPurchaseAsync())
        {
            Status = SyncStatus.Off;
            return false;
        }

        var result = await entitlement.PurchaseSyncAsync();
        LogPurchased(log, result);
        switch (result)
        {
            case SyncPurchaseResult.Succeeded or SyncPurchaseResult.AlreadyPurchased:
                return true;
            case SyncPurchaseResult.Canceled:
                Status = SyncStatus.Off;
                return false;
            default:
                Status = SyncStatus.PurchaseFailed;
                return false;
        }
    }

    private async Task<SyncLicenseState> GetLicenseAsync()
    {
        try
        {
            return await entitlement.GetSyncLicenseAsync();
        }
        catch (Exception ex)
        {
            LogLicenseCheckFailed(log, ex);
            return SyncLicenseState.Unknown;
        }
    }

    /// <summary>ライセンスが無くなったので、同期をオフにする（端末の中のデータと同期フォルダーのファイルは残す）。</summary>
    private async Task StopForLostLicenseAsync()
    {
        LogLicenseLost(log);
        try
        {
            await sync.DisableAsync();
        }
        catch (Exception ex)
        {
            LogFailed(log, ex);
        }

        SetTargetWithoutSync(SyncTarget.Off);
        FolderPath = null;
        Status = SyncStatus.LicenseLost;
    }

    /// <summary>同期先の表示だけを変える（同期を始めたり、やめたりしない）。</summary>
    private void SetTargetWithoutSync(SyncTarget value)
    {
        loading = true;
        try
        {
            Target = value;
        }
        finally
        {
            loading = false;
        }
    }

    private void TaskService_DataChanged(object? sender, EventArgs e)
    {
        // 操作を行ったスレッドで呼ばれるので、UI のスレッドに移してから予約する
        if (context is null)
        {
            RequestSync();
        }
        else
        {
            context.Post(_ => RequestSync(), null);
        }
    }

    private async Task SyncAfterDelayAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(DebounceDelay, time, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await SyncAsync(isUserRequest: false, asksAboutPending: false);
    }

    private async Task RunIntervalAsync(CancellationToken ct)
    {
        while (true)
        {
            try
            {
                await Task.Delay(Interval, time, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await SyncAsync(isUserRequest: false, asksAboutPending: false);
        }
    }

    /// <summary>同期する。同期の途中に求められたときは、終わってからもう一度同期する。</summary>
    /// <param name="isUserRequest">利用者が求めた（「今すぐ同期」、同期をオンにした）か。</param>
    /// <param name="asksAboutPending">「消された可能性がある」ものを見つけたら聞くか（起動、前面、「今すぐ同期」のときだけ。4 章）。</param>
    private Task SyncAsync(bool isUserRequest, bool asksAboutPending)
    {
        if (!IsEnabled || !launched || suspended > 0 || IsChangingTarget)
        {
            return Task.CompletedTask;
        }

        if (isUserRequest)
        {
            startPostponed = false;
        }
        else if (startPostponed)
        {
            return Task.CompletedTask;
        }

        asksAboutPendingInNextRun |= asksAboutPending;
        if (loop is { IsCompleted: false } running)
        {
            // 今の同期が終わったら、もう一度同期する。呼んだ側には、そのもう一度が終わるまでを待たせる
            requestedWhileRunning = true;
            return running;
        }

        loop = RunLoopAsync();
        return loop;
    }

    private async Task RunLoopAsync()
    {
        try
        {
            do
            {
                requestedWhileRunning = false;
                var asks = asksAboutPendingInNextRun;
                asksAboutPendingInNextRun = false;
                await SyncOnceAsync(asks);
            }
            while (requestedWhileRunning && !startPostponed && IsEnabled && suspended == 0 && !IsChangingTarget);
        }
        finally
        {
            loop = null;
        }
    }

    /// <summary>1 回同期し、必要なら利用者に選んでもらう。</summary>
    private async Task SyncOnceAsync(bool asksAboutPending)
    {
        var version = targetVersion;
        Status = SyncStatus.Syncing;
        try
        {
            if (BeforeSync is { } beforeSync)
            {
                await beforeSync();
            }

            var outcome = await sync.SyncAsync(new SyncRequest());
            // 途中で同期先を変えたときは聞かない（前の同期先について選んだことを、新しい同期先に使わないため）
            if (outcome.Kind == SyncOutcomeKind.StartModeRequired && version == targetVersion)
            {
                var mode = await prompts.ChooseStartModeAsync(outcome.StartPrompt!);
                if (version != targetVersion)
                {
                    return;
                }

                if (mode is null)
                {
                    startPostponed = true;
                    Status = SyncStatus.StartPostponed;
                    return;
                }

                outcome = await sync.SyncAsync(new SyncRequest(StartMode: mode));
            }

            await ApplyOutcomeAsync(outcome);
            if (asksAboutPending && version == targetVersion && outcome is { Kind: SyncOutcomeKind.Synced, Pending: { } pending })
            {
                var decision = await prompts.ChoosePendingDecisionAsync(pending);
                if (version != targetVersion)
                {
                    return;
                }

                pendingPostponed = decision is null;
                if (decision is not null)
                {
                    Status = SyncStatus.Syncing;
                    await ApplyOutcomeAsync(await sync.SyncAsync(new SyncRequest(PendingDecision: decision.Value)));
                }
            }
        }
        catch (Exception ex)
        {
            // 同期できなくても、端末の中のデータでそのまま使える
            LogFailed(log, ex);
            Status = SyncStatus.Failed;
        }
    }

    private async Task ApplyOutcomeAsync(SyncOutcome outcome)
    {
        if (outcome.SyncedAt is { } syncedAt)
        {
            LastSyncedAt = syncedAt;
        }

        UnreadableFileCount = outcome.UnreadableFileCount;

        // 同期の途中でオフにしたときは、オフの表示のままにする（受け取ったものは反映する）
        Status = !IsEnabled ? SyncStatus.Off : outcome.Kind switch
        {
            SyncOutcomeKind.Synced => SyncStatus.Synced,
            SyncOutcomeKind.Off => SyncStatus.Off,
            SyncOutcomeKind.OneDriveNotFound => SyncStatus.OneDriveNotFound,
            SyncOutcomeKind.ICloudDriveNotFound => SyncStatus.ICloudDriveNotFound,
            SyncOutcomeKind.ICloudFolderNotFound => SyncStatus.ICloudFolderNotFound,
            SyncOutcomeKind.NeedsAppUpdate => SyncStatus.NeedsAppUpdate,
            SyncOutcomeKind.NotKotoListFolder => SyncStatus.NotKotoListFolder,
            SyncOutcomeKind.StartModeRequired => SyncStatus.StartPostponed,
            _ => SyncStatus.Failed,
        };

        if (outcome.LocalDataChanged && AfterDataReceived is { } reload)
        {
            await reload();
        }

        // 同期先のフォルダーが後からできて、同期できるようになったとき
        if (outcome.Kind == SyncOutcomeKind.Synced && IsEnabled && FolderPath is null)
        {
            var settings = await sync.GetSettingsAsync();
            FolderPath = IsEnabled ? settings.FolderPath : null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "同期のアドオンの購入: {Result}")]
    private static partial void LogPurchased(ILogger logger, SyncPurchaseResult result);

    [LoggerMessage(Level = LogLevel.Warning, Message = "同期のアドオンのライセンスを確かめられませんでした。")]
    private static partial void LogLicenseCheckFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "同期のアドオンのライセンスが無いため、同期を止めました。")]
    private static partial void LogLicenseLost(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "別のプロセスが変えたデータを、画面に反映できませんでした。")]
    private static partial void LogExternalChangeFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "同期の処理に失敗しました。")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
