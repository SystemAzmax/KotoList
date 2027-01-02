using KotoList.Core.Abstractions;

namespace KotoList.Data.Local.Tests;

/// <summary>プロセスをまたぐ排他（<see cref="FileDataLock"/>）。</summary>
public sealed class FileDataLockTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("kotolist-lock-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task 別のロックが取っている間は待ち_放されたら取れる()
    {
        var first = await Create(TimeSpan.FromSeconds(10)).AcquireAsync(Ct);

        var waiting = Create(TimeSpan.FromSeconds(10)).AcquireAsync(Ct);
        await Task.Delay(100, Ct);
        waiting.IsCompleted.ShouldBeFalse();

        first.Dispose();
        (await waiting).Dispose();
    }

    [Fact]
    public async Task 待つ時間を過ぎたら_DataLockTimeoutException()
    {
        using var first = await Create(TimeSpan.FromSeconds(10)).AcquireAsync(Ct);

        await Should.ThrowAsync<DataLockTimeoutException>(() => Create(TimeSpan.FromMilliseconds(100)).AcquireAsync(Ct));
    }

    [Fact]
    public async Task 待つ時間を短くでき_0_でも_1_回は試し_決まった時間より長くはしない()
    {
        using (await Create(TimeSpan.FromSeconds(10)).AcquireAsync(Ct, TimeSpan.Zero))
        {
            await Should.ThrowAsync<DataLockTimeoutException>(
                () => Create(TimeSpan.FromMinutes(1)).AcquireAsync(Ct, TimeSpan.Zero).WaitAsync(TimeSpan.FromSeconds(10), Ct));
            await Should.ThrowAsync<DataLockTimeoutException>(
                () => Create(TimeSpan.FromMilliseconds(100)).AcquireAsync(Ct, TimeSpan.FromMinutes(1)).WaitAsync(TimeSpan.FromSeconds(10), Ct));
        }
    }

    [Fact]
    public async Task フォルダーが無いなど_待っても変わらない失敗は_すぐに伝える()
    {
        var missing = new FileDataLock(Path.Combine(directory, "none", "x.lock"), TimeSpan.FromSeconds(10));

        await Should.ThrowAsync<DirectoryNotFoundException>(() => missing.AcquireAsync(Ct));
    }

    [Fact]
    public async Task 待っている途中で取り消せる()
    {
        using var first = await Create(TimeSpan.FromSeconds(10)).AcquireAsync(Ct);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Should.ThrowAsync<OperationCanceledException>(() => Create(TimeSpan.FromSeconds(10)).AcquireAsync(cancel.Token));
    }

    private FileDataLock Create(TimeSpan timeout) => new(Path.Combine(directory, "kotolist.db.lock"), timeout);
}
