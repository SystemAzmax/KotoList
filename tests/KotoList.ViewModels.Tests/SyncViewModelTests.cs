using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

/// <summary>同期のきっかけと状態（<see cref="SyncViewModel"/>。同期の形式 4 章）。</summary>
public class SyncViewModelTests
{
    private static readonly DateTimeOffset SyncedAt = new(2026, 12, 10, 3, 0, 0, TimeSpan.Zero);

    private const string ICloudFolder = @"C:\Users\me\iCloudDrive\iCloud~com~systemazmax~KotoList\sync";

    private readonly ISyncService sync = Substitute.For<ISyncService>();
    private readonly ISyncPrompts prompts = Substitute.For<ISyncPrompts>();
    private readonly IEntitlementService entitlement = Substitute.For<IEntitlementService>();
    private readonly ITaskItemRepository items = Substitute.For<ITaskItemRepository>();
    private readonly ManualTimeProvider time = new();
    private readonly TaskService taskService;
    private readonly SyncViewModel viewModel;
    private readonly List<SyncRequest> requests = [];

    public SyncViewModelTests()
    {
        items.GetByListAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        var lists = Substitute.For<ITaskListRepository>();
        lists.GetAllAsync(Arg.Any<CancellationToken>()).Returns([new TaskList { Name = "タスク", IsDefault = true }]);
        taskService = new TaskService(
            lists,
            items,
            Substitute.For<ITaskStepRepository>(),
            Substitute.For<IReminderScheduler>(),
            Substitute.For<IClock>());
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.OneDrive, @"C:\OneDrive\Apps\KotoList\sync", null));
        sync.When(s => s.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>()))
            .Do(call => requests.Add(call.Arg<SyncRequest>()));
        sync.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>())
            .Returns(new SyncOutcome(SyncOutcomeKind.Synced) { SyncedAt = SyncedAt });
        entitlement.GetSyncLicenseAsync().Returns(SyncLicenseState.Licensed);
        viewModel = new SyncViewModel(sync, entitlement, taskService, prompts, time);
    }

    // ---- きっかけ ----

    [Fact]
    public async Task 起動したら_設定を読んで同期する()
    {
        await viewModel.OnLaunchedAsync();

        viewModel.IsEnabled.ShouldBeTrue();
        viewModel.FolderPath.ShouldBe(@"C:\OneDrive\Apps\KotoList\sync");
        viewModel.Status.ShouldBe(SyncStatus.Synced);
        viewModel.LastSyncedAt.ShouldBe(SyncedAt);
        requests.ShouldBe([new SyncRequest()]);
    }

    [Fact]
    public async Task 同期をオンにしていなければ_起動しても変えても同期しない()
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.Off, null, null));

        await viewModel.OnLaunchedAsync();
        await AddTaskAsync();
        time.Advance(SyncViewModel.DebounceDelay);

        viewModel.Status.ShouldBe(SyncStatus.Off);
        requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task 起動する前は_前面に来ても同期しない()
    {
        viewModel.OnActivated();
        await Task.Yield();

        requests.ShouldBeEmpty();
        viewModel.OnDeactivated();
    }

    [Fact]
    public async Task 変えてから2秒後に同期し_続けて変えたらまとめる()
    {
        await viewModel.OnLaunchedAsync();
        requests.Clear();

        await AddTaskAsync();
        time.Advance(TimeSpan.FromSeconds(1.5));
        await AddTaskAsync();
        time.Advance(TimeSpan.FromSeconds(1.5));
        requests.ShouldBeEmpty();

        time.Advance(TimeSpan.FromSeconds(0.5));
        await WaitUntilAsync(() => requests.Count == 1);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task 前面に戻ったら同期し_前面にいる間は1分ごとに同期し_前面でなくなったらやめる()
    {
        await viewModel.OnLaunchedAsync();
        requests.Clear();

        viewModel.OnActivated();
        await WaitUntilAsync(() => requests.Count == 1);

        time.Advance(SyncViewModel.Interval);
        await WaitUntilAsync(() => requests.Count == 2);

        viewModel.OnDeactivated();
        time.Advance(SyncViewModel.Interval * 3);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task 同期の途中に求められたら_終わってからもう一度同期する()
    {
        await viewModel.OnLaunchedAsync();
        requests.Clear();
        var first = new TaskCompletionSource<SyncOutcome>();
        sync.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>())
            .Returns(first.Task, Task.FromResult(new SyncOutcome(SyncOutcomeKind.Synced)));

        var running = viewModel.SyncNowCommand.ExecuteAsync(null);
        viewModel.IsSyncing.ShouldBeTrue();
        viewModel.OnActivated();
        viewModel.OnDeactivated();
        requests.Count.ShouldBe(1);

        first.SetResult(new SyncOutcome(SyncOutcomeKind.Synced));
        await running;

        requests.Count.ShouldBe(2);
        viewModel.IsSyncing.ShouldBeFalse();
    }

    [Fact]
    public async Task 同期の前に編集中の内容を保存し_受け取ったら読み込み直す()
    {
        var order = new List<string>();
        viewModel.BeforeSync = () =>
        {
            order.Add("保存");
            return Task.CompletedTask;
        };
        viewModel.AfterDataReceived = () =>
        {
            order.Add("読み込み直し");
            return Task.CompletedTask;
        };
        sync.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                order.Add("同期");
                return new SyncOutcome(SyncOutcomeKind.Synced) { LocalDataChanged = true };
            });

        await viewModel.OnLaunchedAsync();

        order.ShouldBe(["保存", "同期", "読み込み直し"]);
    }

    [Fact]
    public async Task 受け取ったものが無ければ_読み込み直さない()
    {
        var reloaded = false;
        viewModel.AfterDataReceived = () =>
        {
            reloaded = true;
            return Task.CompletedTask;
        };

        await viewModel.OnLaunchedAsync();

        reloaded.ShouldBeFalse();
    }

    // ---- 始め方（3.8） ----

    [Fact]
    public async Task 始め方を聞き_選んだ合わせ方でもう一度同期する()
    {
        var prompt = new SyncStartPrompt(2, 3, 4, 5);
        SetOutcomes(new SyncOutcome(SyncOutcomeKind.StartModeRequired) { StartPrompt = prompt }, Synced());
        prompts.ChooseStartModeAsync(prompt).Returns(SyncStartMode.UseRemote);

        await viewModel.OnLaunchedAsync();

        requests.ShouldBe([new SyncRequest(), new SyncRequest(StartMode: SyncStartMode.UseRemote)]);
        viewModel.Status.ShouldBe(SyncStatus.Synced);
    }

    [Fact]
    public async Task 始め方をあとでにしたら_自動では同期せず_今すぐ同期でまた聞く()
    {
        var required = new SyncOutcome(SyncOutcomeKind.StartModeRequired) { StartPrompt = new SyncStartPrompt(1, 1, 1, 1) };
        SetOutcomes(required, required);
        prompts.ChooseStartModeAsync(Arg.Any<SyncStartPrompt>()).Returns((SyncStartMode?)null);

        await viewModel.OnLaunchedAsync();
        viewModel.Status.ShouldBe(SyncStatus.StartPostponed);
        await AddTaskAsync();
        time.Advance(SyncViewModel.DebounceDelay);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        requests.Count.ShouldBe(1);

        await viewModel.SyncNowCommand.ExecuteAsync(null);

        requests.Count.ShouldBe(2);
        await prompts.Received(2).ChooseStartModeAsync(Arg.Any<SyncStartPrompt>());
    }

    // ---- 消された可能性があるもの（3.9） ----

    [Fact]
    public async Task 消された可能性があるものを聞き_選んだことで同期する()
    {
        var pending = new SyncPendingSummary(1, 2, [new SyncPendingGroup("買い物", true, 2)]);
        SetOutcomes(Synced() with { Pending = pending }, Synced());
        prompts.ChoosePendingDecisionAsync(pending).Returns(SyncPendingDecision.RestoreAll);

        await viewModel.OnLaunchedAsync();

        requests.ShouldBe([new SyncRequest(), new SyncRequest(PendingDecision: SyncPendingDecision.RestoreAll)]);
    }

    [Fact]
    public async Task 消された可能性があるものは_変えたあとの同期では聞かない()
    {
        await viewModel.OnLaunchedAsync();
        SetOutcomes(Synced() with { Pending = new SyncPendingSummary(0, 1, []) });

        await AddTaskAsync();
        time.Advance(SyncViewModel.DebounceDelay);
        await WaitUntilAsync(() => requests.Count == 2);

        await prompts.DidNotReceive().ChoosePendingDecisionAsync(Arg.Any<SyncPendingSummary>());
    }

    [Fact]
    public async Task 消された可能性があるものをあとでにしたら_何もしない()
    {
        SetOutcomes(Synced() with { Pending = new SyncPendingSummary(0, 1, []) });
        prompts.ChoosePendingDecisionAsync(Arg.Any<SyncPendingSummary>()).Returns((SyncPendingDecision?)null);

        await viewModel.OnLaunchedAsync();

        requests.ShouldBe([new SyncRequest()]);
    }

    [Fact]
    public async Task 消された可能性があるものをあとでにしたら_前面に戻ったときは聞かず_今すぐ同期では聞く()
    {
        SetOutcomes(Synced() with { Pending = new SyncPendingSummary(1, 0, []) });
        await viewModel.OnLaunchedAsync();
        await prompts.Received(1).ChoosePendingDecisionAsync(Arg.Any<SyncPendingSummary>());

        viewModel.OnActivated();
        await WaitUntilAsync(() => !viewModel.IsSyncing);
        viewModel.OnDeactivated();
        await prompts.Received(1).ChoosePendingDecisionAsync(Arg.Any<SyncPendingSummary>());

        await viewModel.SyncNowCommand.ExecuteAsync(null);
        await prompts.Received(2).ChoosePendingDecisionAsync(Arg.Any<SyncPendingSummary>());
    }

    // ---- オン・オフと状態 ----

    [Fact]
    public async Task オンにすると同期を始め_オフにするとやめる()
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.Off, null, null));
        await viewModel.OnLaunchedAsync();

        viewModel.Target = SyncTarget.OneDrive;
        await WaitUntilAsync(() => requests.Count == 1);
        await sync.Received(1).EnableAsync(SyncTarget.OneDrive, Arg.Any<CancellationToken>());

        viewModel.Target = SyncTarget.Off;
        await WaitUntilAsync(() => viewModel.Status == SyncStatus.Off);
        await sync.Received(1).DisableAsync(Arg.Any<CancellationToken>());
        viewModel.SyncNowCommand.CanExecute(null).ShouldBeFalse();
    }

    [Theory]
    [InlineData(SyncOutcomeKind.OneDriveNotFound, SyncStatus.OneDriveNotFound)]
    [InlineData(SyncOutcomeKind.ICloudDriveNotFound, SyncStatus.ICloudDriveNotFound)]
    [InlineData(SyncOutcomeKind.ICloudFolderNotFound, SyncStatus.ICloudFolderNotFound)]
    [InlineData(SyncOutcomeKind.NeedsAppUpdate, SyncStatus.NeedsAppUpdate)]
    [InlineData(SyncOutcomeKind.NotKotoListFolder, SyncStatus.NotKotoListFolder)]
    [InlineData(SyncOutcomeKind.Failed, SyncStatus.Failed)]
    public async Task 同期できなかった理由を状態に出す(SyncOutcomeKind kind, SyncStatus status)
    {
        SetOutcomes(new SyncOutcome(kind));

        await viewModel.OnLaunchedAsync();

        viewModel.Status.ShouldBe(status);
        viewModel.LastSyncedAt.ShouldBeNull();
    }

    [Fact]
    public async Task 読めなかったファイルの数を出す()
    {
        SetOutcomes(Synced() with { UnreadableFileCount = 3 });

        await viewModel.OnLaunchedAsync();

        viewModel.UnreadableFileCount.ShouldBe(3);
    }

    [Fact]
    public async Task バックアップを読み込んでいる間は同期せず_読み込んだらこの端末のデータを使うようにして同期する()
    {
        await viewModel.OnLaunchedAsync();
        requests.Clear();

        await viewModel.BeginBackupRestoreAsync();
        await AddTaskAsync();
        time.Advance(SyncViewModel.DebounceDelay);
        viewModel.OnActivated();
        await viewModel.SyncInBackgroundAsync();
        requests.ShouldBeEmpty();

        await viewModel.EndBackupRestoreAsync(restored: true);

        await sync.Received(1).UseLocalDataOnNextSyncAsync(Arg.Any<CancellationToken>());
        requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task バックアップを読み込む前に_走っている同期が終わるのを待つ()
    {
        await viewModel.OnLaunchedAsync();
        var first = new TaskCompletionSource<SyncOutcome>();
        sync.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>()).Returns(first.Task);
        var running = viewModel.SyncNowCommand.ExecuteAsync(null);

        var begin = viewModel.BeginBackupRestoreAsync();
        begin.IsCompleted.ShouldBeFalse();

        first.SetResult(Synced());
        await begin;
        await running;
    }

    [Fact]
    public async Task バックアップを読み込めなかったら_この端末のデータを使う旗は立てず_同期を元に戻す()
    {
        await viewModel.OnLaunchedAsync();
        requests.Clear();

        await viewModel.BeginBackupRestoreAsync();
        await viewModel.EndBackupRestoreAsync(restored: false);

        await sync.DidNotReceive().UseLocalDataOnNextSyncAsync(Arg.Any<CancellationToken>());
        requests.ShouldBeEmpty();
        await viewModel.SyncInBackgroundAsync();
        requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task すぐ同期するとき_同期の途中なら_続けて行う同期が終わるまで待つ()
    {
        await viewModel.OnLaunchedAsync();
        requests.Clear();
        var first = new TaskCompletionSource<SyncOutcome>();
        sync.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>())
            .Returns(first.Task, Task.FromResult(Synced()));
        var running = viewModel.SyncNowCommand.ExecuteAsync(null);

        var waiting = viewModel.SyncInBackgroundAsync();
        waiting.IsCompleted.ShouldBeFalse();

        first.SetResult(Synced());
        await waiting;
        requests.Count.ShouldBe(2);
        await running;
    }

    [Fact]
    public async Task 同期の途中でオフにしたら_終わってもオフの表示のままで_消された可能性があるものも聞かない()
    {
        await viewModel.OnLaunchedAsync();
        var first = new TaskCompletionSource<SyncOutcome>();
        sync.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>()).Returns(first.Task);
        var running = viewModel.SyncNowCommand.ExecuteAsync(null);

        viewModel.Target = SyncTarget.Off;
        await WaitUntilAsync(() => viewModel.Status == SyncStatus.Off);
        first.SetResult(Synced() with { Pending = new SyncPendingSummary(1, 0, []) });
        await running;

        viewModel.Status.ShouldBe(SyncStatus.Off);
        await prompts.DidNotReceive().ChoosePendingDecisionAsync(Arg.Any<SyncPendingSummary>());
    }

    [Fact]
    public async Task 起動したときに同期の設定を読めなくても_例外にせず失敗と出す()
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns<SyncSettings>(_ => throw new IOException("ロック"));

        await viewModel.OnLaunchedAsync();

        viewModel.Status.ShouldBe(SyncStatus.Failed);
        requests.ShouldBeEmpty();
    }

    // ---- 同期先の切り替え ----

    [Fact]
    public async Task 同期先を変えたら_新しい同期先で同期し直し_場所と日時を出し直す()
    {
        await viewModel.OnLaunchedAsync();
        requests.Clear();
        SetICloudSettings();

        viewModel.Target = SyncTarget.ICloudDrive;
        await WaitUntilAsync(() => requests.Count == 1 && !viewModel.IsSyncing);

        await sync.Received(1).EnableAsync(SyncTarget.ICloudDrive, Arg.Any<CancellationToken>());
        await sync.DidNotReceive().DisableAsync(Arg.Any<CancellationToken>());
        viewModel.FolderPath.ShouldBe(ICloudFolder);
        viewModel.Status.ShouldBe(SyncStatus.Synced);
    }

    [Fact]
    public async Task 同期の途中で同期先を変えたら_前の同期先の始め方は聞かず_終わってから切り替える()
    {
        await viewModel.OnLaunchedAsync();
        var first = new TaskCompletionSource<SyncOutcome>();
        sync.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>()).Returns(first.Task, Task.FromResult(Synced()));
        var running = viewModel.SyncNowCommand.ExecuteAsync(null);
        requests.Clear();
        SetICloudSettings();

        viewModel.Target = SyncTarget.ICloudDrive;
        await viewModel.SyncInBackgroundAsync();
        await sync.DidNotReceive().EnableAsync(Arg.Any<SyncTarget>(), Arg.Any<CancellationToken>());

        first.SetResult(new SyncOutcome(SyncOutcomeKind.StartModeRequired) { StartPrompt = new SyncStartPrompt(1, 1, 1, 1) });
        await running;
        await WaitUntilAsync(() => requests.Count == 1 && !viewModel.IsSyncing);

        await sync.Received(1).EnableAsync(SyncTarget.ICloudDrive, Arg.Any<CancellationToken>());
        await prompts.DidNotReceive().ChooseStartModeAsync(Arg.Any<SyncStartPrompt>());
        requests.ShouldBe([new SyncRequest()]);
        viewModel.Status.ShouldBe(SyncStatus.Synced);
    }

    [Fact]
    public async Task 続けて同期先を変えたら_最後に選んだものだけを使う()
    {
        await viewModel.OnLaunchedAsync();
        var first = new TaskCompletionSource<SyncOutcome>();
        sync.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>()).Returns(first.Task, Task.FromResult(Synced()));
        var running = viewModel.SyncNowCommand.ExecuteAsync(null);
        requests.Clear();

        viewModel.Target = SyncTarget.ICloudDrive;
        viewModel.Target = SyncTarget.OneDrive;
        first.SetResult(Synced());
        await running;
        await WaitUntilAsync(() => requests.Count == 1 && !viewModel.IsSyncing);

        await sync.DidNotReceive().EnableAsync(SyncTarget.ICloudDrive, Arg.Any<CancellationToken>());
        await sync.Received(1).EnableAsync(SyncTarget.OneDrive, Arg.Any<CancellationToken>());
        viewModel.Target.ShouldBe(SyncTarget.OneDrive);
    }

    [Fact]
    public async Task 同期先を変えている途中で設定を読み直しても_選んだものを元に戻さない()
    {
        await viewModel.OnLaunchedAsync();
        var enabling = new TaskCompletionSource();
        sync.EnableAsync(Arg.Any<SyncTarget>(), Arg.Any<CancellationToken>()).Returns(enabling.Task);

        viewModel.Target = SyncTarget.ICloudDrive;
        await viewModel.LoadSettingsAsync();

        viewModel.Target.ShouldBe(SyncTarget.ICloudDrive);
        enabling.SetResult();
    }

    [Fact]
    public async Task 同期先のフォルダーが後からできたら_同期したときに場所を出す()
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.ICloudDrive, null, null));
        SetOutcomes(new SyncOutcome(SyncOutcomeKind.ICloudFolderNotFound), Synced());
        await viewModel.OnLaunchedAsync();
        viewModel.FolderPath.ShouldBeNull();
        SetICloudSettings();

        await viewModel.SyncNowCommand.ExecuteAsync(null);

        viewModel.FolderPath.ShouldBe(ICloudFolder);
    }

    [Fact]
    public async Task 同期をやめたら_場所と日時を出さず_出さないことを知らせる()
    {
        await viewModel.OnLaunchedAsync();
        viewModel.HasFolderPath.ShouldBeTrue();
        viewModel.ShowsLastSyncedAt.ShouldBeTrue();
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.Target = SyncTarget.Off;
        await WaitUntilAsync(() => viewModel.Status == SyncStatus.Off && !viewModel.HasFolderPath);

        viewModel.ShowsLastSyncedAt.ShouldBeFalse();
        changed.ShouldContain(nameof(SyncViewModel.HasFolderPath));
        changed.ShouldContain(nameof(SyncViewModel.ShowsLastSyncedAt));
    }

    [Fact]
    public async Task 同期先を変えて合わせ方をあとでにしたら_前の同期先の日時を出さない()
    {
        await viewModel.OnLaunchedAsync();
        viewModel.ShowsLastSyncedAt.ShouldBeTrue();
        SetICloudSettings();
        SetOutcomes(new SyncOutcome(SyncOutcomeKind.StartModeRequired) { StartPrompt = new SyncStartPrompt(1, 1, 1, 1) });
        prompts.ChooseStartModeAsync(Arg.Any<SyncStartPrompt>()).Returns((SyncStartMode?)null);

        viewModel.Target = SyncTarget.ICloudDrive;
        await WaitUntilAsync(() => viewModel.Status == SyncStatus.StartPostponed);

        viewModel.LastSyncedAt.ShouldBeNull();
        viewModel.ShowsLastSyncedAt.ShouldBeFalse();
    }

    // ---- 別のプロセス（MCP サーバー）が変えたとき ----

    [Fact]
    public async Task 別のプロセスが変えたら_編集中の内容を保存してから読み込み直し_2秒後に同期する()
    {
        await viewModel.OnLaunchedAsync();
        requests.Clear();
        var calls = new List<string>();
        viewModel.BeforeSync = () => Record("保存");
        viewModel.AfterExternalChange = () => Record("読み込み");

        await viewModel.OnExternalDataChangedAsync();

        calls.ShouldBe(["保存", "読み込み"]);
        requests.ShouldBeEmpty();
        time.Advance(SyncViewModel.DebounceDelay);
        await WaitUntilAsync(() => requests.Count == 1);

        Task Record(string name)
        {
            calls.Add(name);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task 同期をオンにしていなくても_別のプロセスが変えたら読み込み直す()
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.Off, null, null));
        await viewModel.OnLaunchedAsync();
        var reloads = 0;
        viewModel.AfterExternalChange = () => Task.FromResult(reloads++);

        await viewModel.OnExternalDataChangedAsync();
        time.Advance(SyncViewModel.DebounceDelay);

        reloads.ShouldBe(1);
        requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task 読み込み直している間に何度知らされても_終わってからもう1回だけ読み込み直す()
    {
        await viewModel.OnLaunchedAsync();
        var release = new TaskCompletionSource();
        var reloads = 0;
        viewModel.AfterExternalChange = () => ++reloads == 1 ? release.Task : Task.CompletedTask;

        var first = viewModel.OnExternalDataChangedAsync();
        await viewModel.OnExternalDataChangedAsync();
        await viewModel.OnExternalDataChangedAsync();
        reloads.ShouldBe(1);

        release.SetResult();
        await first;
        reloads.ShouldBe(2);
    }

    [Fact]
    public async Task 読み込み直しに失敗しても_次に知らされたら読み込み直す()
    {
        await viewModel.OnLaunchedAsync();
        var reloads = 0;
        viewModel.AfterExternalChange = () => ++reloads == 1 ? throw new InvalidOperationException() : Task.CompletedTask;

        await viewModel.OnExternalDataChangedAsync();
        await viewModel.OnExternalDataChangedAsync();

        reloads.ShouldBe(2);
    }

    // ---- 購入（設計書 10.2） ----

    [Fact]
    public async Task Windows版は無料なので_オンにするときに購入の案内を出さずに同期を始める()
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.Off, null, null));
        var free = new SyncViewModel(sync, new FreeEntitlementService(), taskService, prompts, time);
        await free.OnLaunchedAsync();

        free.Target = SyncTarget.OneDrive;
        await WaitUntilAsync(() => requests.Count == 1);

        await prompts.DidNotReceive().ConfirmPurchaseAsync();
        await sync.Received(1).EnableAsync(SyncTarget.OneDrive, Arg.Any<CancellationToken>());
        free.IsEnabled.ShouldBeTrue();
    }

    [Fact]
    public async Task Windows版は無料なので_起動したときに同期を止めない()
    {
        var free = new SyncViewModel(sync, new FreeEntitlementService(), taskService, prompts, time);

        await free.OnLaunchedAsync();

        await sync.DidNotReceive().DisableAsync(Arg.Any<CancellationToken>());
        free.IsEnabled.ShouldBeTrue();
        free.Status.ShouldBe(SyncStatus.Synced);
    }

    [Fact]
    public async Task 購入していなければ_オンにするときに購入するか聞き_やめたらオフに戻す()
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.Off, null, null));
        entitlement.GetSyncLicenseAsync().Returns(SyncLicenseState.NotLicensed);
        prompts.ConfirmPurchaseAsync().Returns(false);
        await viewModel.OnLaunchedAsync();

        viewModel.Target = SyncTarget.OneDrive;
        await WaitUntilAsync(() => !viewModel.IsEnabled);

        await prompts.Received(1).ConfirmPurchaseAsync();
        await entitlement.DidNotReceive().PurchaseSyncAsync();
        await sync.DidNotReceive().EnableAsync(Arg.Any<SyncTarget>(), Arg.Any<CancellationToken>());
        viewModel.Status.ShouldBe(SyncStatus.Off);
        requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(SyncPurchaseResult.Succeeded)]
    [InlineData(SyncPurchaseResult.AlreadyPurchased)]
    public async Task 購入したら_同期を始める(SyncPurchaseResult result)
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.Off, null, null));
        entitlement.GetSyncLicenseAsync().Returns(SyncLicenseState.NotLicensed);
        prompts.ConfirmPurchaseAsync().Returns(true);
        entitlement.PurchaseSyncAsync().Returns(result);
        await viewModel.OnLaunchedAsync();

        viewModel.Target = SyncTarget.OneDrive;
        await WaitUntilAsync(() => requests.Count == 1);

        await sync.Received(1).EnableAsync(SyncTarget.OneDrive, Arg.Any<CancellationToken>());
        viewModel.IsEnabled.ShouldBeTrue();
    }

    [Theory]
    [InlineData(SyncPurchaseResult.Canceled, SyncStatus.Off)]
    [InlineData(SyncPurchaseResult.NetworkError, SyncStatus.PurchaseFailed)]
    [InlineData(SyncPurchaseResult.Failed, SyncStatus.PurchaseFailed)]
    public async Task 購入しなかったら_オフに戻して理由を出す(SyncPurchaseResult result, SyncStatus status)
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.Off, null, null));
        entitlement.GetSyncLicenseAsync().Returns(SyncLicenseState.NotLicensed);
        prompts.ConfirmPurchaseAsync().Returns(true);
        entitlement.PurchaseSyncAsync().Returns(result);
        await viewModel.OnLaunchedAsync();

        viewModel.Target = SyncTarget.OneDrive;
        await WaitUntilAsync(() => !viewModel.IsEnabled);

        viewModel.Status.ShouldBe(status);
        await sync.DidNotReceive().EnableAsync(Arg.Any<SyncTarget>(), Arg.Any<CancellationToken>());
        requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task 購入を確かめられないときも_オンにするときは購入の画面に進む()
    {
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.Off, null, null));
        entitlement.GetSyncLicenseAsync().Returns(SyncLicenseState.Unknown);
        prompts.ConfirmPurchaseAsync().Returns(true);
        entitlement.PurchaseSyncAsync().Returns(SyncPurchaseResult.AlreadyPurchased);
        await viewModel.OnLaunchedAsync();

        viewModel.Target = SyncTarget.OneDrive;
        await WaitUntilAsync(() => requests.Count == 1);

        await entitlement.Received(1).PurchaseSyncAsync();
    }

    [Fact]
    public async Task 起動したときにライセンスが無くなっていたら_同期を止める()
    {
        entitlement.GetSyncLicenseAsync().Returns(SyncLicenseState.NotLicensed);

        await viewModel.OnLaunchedAsync();

        await sync.Received(1).DisableAsync(Arg.Any<CancellationToken>());
        viewModel.IsEnabled.ShouldBeFalse();
        viewModel.Status.ShouldBe(SyncStatus.LicenseLost);
        requests.ShouldBeEmpty();
        await prompts.DidNotReceive().ConfirmPurchaseAsync();
    }

    [Fact]
    public async Task 起動したときにライセンスを確かめられなくても_同期を続ける()
    {
        entitlement.GetSyncLicenseAsync().Returns(SyncLicenseState.Unknown);

        await viewModel.OnLaunchedAsync();

        await sync.DidNotReceive().DisableAsync(Arg.Any<CancellationToken>());
        viewModel.IsEnabled.ShouldBeTrue();
        requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ライセンスを確かめるときの例外は_確かめられなかったとして同期を続ける()
    {
        entitlement.GetSyncLicenseAsync().Returns<SyncLicenseState>(_ => throw new InvalidOperationException("ストア"));

        await viewModel.OnLaunchedAsync();

        viewModel.IsEnabled.ShouldBeTrue();
        requests.Count.ShouldBe(1);
    }

    // ---- 内部 ----

    private static SyncOutcome Synced() => new(SyncOutcomeKind.Synced) { SyncedAt = SyncedAt };

    /// <summary>同期の結果を、呼ばれた順に返すようにする（最後のものは繰り返す）。</summary>
    private void SetOutcomes(SyncOutcome first, params SyncOutcome[] rest) =>
        sync.SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(first), [.. rest.Select(Task.FromResult)]);

    /// <summary>タスクを足す（TaskService の DataChanged が呼ばれる）。</summary>
    private Task AddTaskAsync() => taskService.AddTaskAsync(Guid.NewGuid(), "牛乳", ct: TestContext.Current.CancellationToken);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        condition().ShouldBeTrue();
    }

    private void SetICloudSettings() =>
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new SyncSettings(SyncTarget.ICloudDrive, ICloudFolder, null));

    [Fact]
    public async Task 起動したときに同期の設定を読めなければ_前面に戻ったときにもう一度試す()
    {
        var fails = true;
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(_ => fails
            ? throw new IOException()
            : new SyncSettings(SyncTarget.OneDrive, "C:\\sync", null));
        await viewModel.OnLaunchedAsync();
        viewModel.Status.ShouldBe(SyncStatus.Failed);

        fails = false;
        viewModel.OnActivated();

        viewModel.Target.ShouldBe(SyncTarget.OneDrive);
        await sync.Received(1).SyncAsync(Arg.Any<SyncRequest>(), Arg.Any<CancellationToken>());
        viewModel.OnDeactivated();
    }

    [Theory]
    [InlineData(SyncTarget.Off, SyncStatus.Off, 0)]
    [InlineData(SyncTarget.OneDrive, SyncStatus.Synced, 1)]
    public async Task 起動したときに同期の設定を読めなくても_設定画面を開いて読めたら_表示を戻して同期を始める(
        SyncTarget target, SyncStatus expected, int syncs)
    {
        var fails = true;
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(_ => fails
            ? throw new IOException()
            : new SyncSettings(target, "C:\\sync", null));
        await viewModel.OnLaunchedAsync();

        // まだ読めない間は、失敗のまま
        await Should.ThrowAsync<IOException>(viewModel.LoadSettingsAsync);
        viewModel.Status.ShouldBe(SyncStatus.Failed);

        fails = false;
        await viewModel.LoadSettingsAsync();
        await WaitUntilAsync(() => viewModel.Status == expected);
        requests.Count.ShouldBe(syncs);

        if (target != SyncTarget.Off)
        {
            await viewModel.SyncNowCommand.ExecuteAsync(null);
            requests.Count.ShouldBe(syncs + 1);
        }
    }

    [Fact]
    public async Task 起動したときに読めず_前面に戻って読めたら_同期がオフでも失敗の表示を戻す()
    {
        var fails = true;
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(_ => fails
            ? throw new IOException()
            : new SyncSettings(SyncTarget.Off, null, null));
        await viewModel.OnLaunchedAsync();

        fails = false;
        viewModel.OnActivated();

        await WaitUntilAsync(() => viewModel.Status == SyncStatus.Off);
        viewModel.OnDeactivated();
    }

    [Fact]
    public async Task 起動したときに同期の設定を読めなくても_同期先を選んだら同期する()
    {
        var fails = true;
        sync.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(_ => fails
            ? throw new IOException()
            : new SyncSettings(SyncTarget.OneDrive, "C:\\sync", null));
        await viewModel.OnLaunchedAsync();

        fails = false;
        viewModel.Target = SyncTarget.OneDrive;

        await WaitUntilAsync(() => requests.Count == 1 && viewModel.Status == SyncStatus.Synced);
    }
}
