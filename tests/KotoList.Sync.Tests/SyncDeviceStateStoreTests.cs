using KotoList.Core.Models;

namespace KotoList.Sync.Tests;

public sealed class SyncDeviceStateStoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "KotoList.Sync.Tests", Guid.NewGuid().ToString("N"));
    private string? machineKey = "pc-a";

    private string FilePath => Path.Combine(root, SyncDeviceStateStore.FileName);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task 無ければ新しい端末のIDで作り_同期していない状態にする()
    {
        var state = await CreateStore().LoadAsync(Ct);

        state.DeviceId.ShouldNotBe(Guid.Empty);
        state.Target.ShouldBe(SyncTarget.Off);
        state.LastSyncedAt.ShouldBeNull();
        File.Exists(FilePath).ShouldBeTrue();
        (await CreateStore().LoadAsync(Ct)).DeviceId.ShouldBe(state.DeviceId);
    }

    [Fact]
    public async Task 保存した値を読める()
    {
        var store = CreateStore();
        var state = await store.LoadAsync(Ct);
        var listId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        state.Target = SyncTarget.OneDrive;
        state.SeenListIds = [listId];
        state.SeenTaskIds = [taskId, listId];
        state.PendingListIds = [listId];
        state.PendingTaskIds = [taskId];
        state.LastSyncedAt = new DateTimeOffset(2026, 12, 21, 3, 0, 0, 5, TimeSpan.Zero);
        state.UseLocalDataOnNextSync = true;

        await store.SaveAsync(state, Ct);
        var read = await CreateStore().LoadAsync(Ct);

        read.DeviceId.ShouldBe(state.DeviceId);
        read.Target.ShouldBe(SyncTarget.OneDrive);
        read.SeenListIds.ShouldBe([listId]);
        read.SeenTaskIds.ShouldBe([taskId, listId], ignoreOrder: true);
        read.PendingListIds.ShouldBe([listId]);
        read.PendingTaskIds.ShouldBe([taskId]);
        read.LastSyncedAt.ShouldBe(state.LastSyncedAt);
        read.UseLocalDataOnNextSync.ShouldBeTrue();
    }

    [Theory]
    [InlineData(SyncTarget.Off)]
    [InlineData(SyncTarget.OneDrive)]
    [InlineData(SyncTarget.ICloudDrive)]
    public async Task 同期先を覚える(SyncTarget target)
    {
        var state = await CreateStore().LoadAsync(Ct);
        state.Target = target;

        await CreateStore().SaveAsync(state, Ct);

        (await CreateStore().LoadAsync(Ct)).Target.ShouldBe(target);
    }

    [Fact]
    public async Task 別のPCから移ってきたら_端末のIDを作り直し_同期していない状態に戻す()
    {
        var store = CreateStore();
        var state = await store.LoadAsync(Ct);
        state.Target = SyncTarget.OneDrive;
        state.SeenTaskIds = [Guid.NewGuid()];
        await store.SaveAsync(state, Ct);

        machineKey = "pc-b";
        var moved = await CreateStore().LoadAsync(Ct);

        moved.DeviceId.ShouldNotBe(state.DeviceId);
        moved.Target.ShouldBe(SyncTarget.Off);
        moved.SeenTaskIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task PCを見分ける値が取れないときは_同じPCとみなす()
    {
        var state = await CreateStore().LoadAsync(Ct);

        machineKey = null;

        (await CreateStore().LoadAsync(Ct)).DeviceId.ShouldBe(state.DeviceId);
    }

    [Fact]
    public async Task 読めないファイルなら作り直す()
    {
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(FilePath, "{ 壊れた", Ct);

        var state = await CreateStore().LoadAsync(Ct);

        state.DeviceId.ShouldNotBe(Guid.Empty);
        (await CreateStore().LoadAsync(Ct)).DeviceId.ShouldBe(state.DeviceId);
    }

    [Fact]
    public void ResetBookkeeping_覚えたIDを忘れ_端末のIDと同期先は残す()
    {
        var state = SyncDeviceState.CreateNew();
        var deviceId = state.DeviceId;
        state.Target = SyncTarget.OneDrive;
        state.SeenListIds = [Guid.NewGuid()];
        state.PendingTaskIds = [Guid.NewGuid()];
        state.LastSyncedAt = DateTimeOffset.UnixEpoch;
        state.UseLocalDataOnNextSync = true;

        state.ResetBookkeeping();

        state.DeviceId.ShouldBe(deviceId);
        state.Target.ShouldBe(SyncTarget.OneDrive);
        state.SeenListIds.ShouldBeEmpty();
        state.PendingTaskIds.ShouldBeEmpty();
        state.LastSyncedAt.ShouldBeNull();
        state.UseLocalDataOnNextSync.ShouldBeFalse();
    }

    private SyncDeviceStateStore CreateStore() => new(FilePath, () => machineKey);

    [Fact]
    public async Task ほかのプログラムが開いていて読めないときは_作り直さずに失敗し_あとで読める()
    {
        var state = await CreateStore().LoadAsync(Ct);
        state.Target = SyncTarget.OneDrive;
        await CreateStore().SaveAsync(state, Ct);

        await using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Should.ThrowAsync<IOException>(() => CreateStore().LoadAsync(Ct));
        }

        var read = await CreateStore().LoadAsync(Ct);
        read.DeviceId.ShouldBe(state.DeviceId);
        read.Target.ShouldBe(SyncTarget.OneDrive);
    }
}
