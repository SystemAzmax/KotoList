using KotoList.Core.Models;

namespace KotoList.Sync.Tests;

/// <summary><see cref="PlainSyncFileSystem"/> と <see cref="OneDriveSyncLocation"/>、<see cref="ICloudDriveSyncLocation"/> のテスト。一時フォルダーを使う。</summary>
public sealed class FileSystemTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "KotoList.Sync.Tests", Guid.NewGuid().ToString("N"));
    private readonly PlainSyncFileSystem files = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task 無いフォルダーと無いファイルはエラーにしない()
    {
        var missing = Path.Combine(root, "missing");

        (await files.GetFileNamesAsync(missing, Ct)).ShouldBeEmpty();
        (await files.ReadAsync(Path.Combine(missing, "a.json"), Ct)).ShouldBeNull();
        await files.RemoveAsync(Path.Combine(missing, "a.json"), Ct);
    }

    [Fact]
    public async Task 書くとフォルダーを作り_読めて_一時ファイルが残らない()
    {
        var path = Path.Combine(root, "tasks", "a.json");

        await files.WriteAsync([1, 2, 3], path, Ct);
        await files.WriteAsync([4, 5], path, Ct);

        (await files.ReadAsync(path, Ct)).ShouldBe(new byte[] { 4, 5 });
        (await files.GetFileNamesAsync(Path.Combine(root, "tasks"), Ct)).ShouldBe(["a.json"]);
    }

    [Fact]
    public async Task 消したファイルは読めない()
    {
        var path = Path.Combine(root, "a.json");
        await files.WriteAsync([1], path, Ct);

        await files.RemoveAsync(path, Ct);

        (await files.ReadAsync(path, Ct)).ShouldBeNull();
    }

    [Fact]
    public void OneDrive_同期フォルダーはAppsのKotoListのsync()
    {
        Directory.CreateDirectory(root);

        OneDriveSyncLocation.Detect(root).ShouldBe(Path.Combine(root, "Apps", "KotoList", "sync"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void OneDrive_無ければnull(string? folder)
    {
        OneDriveSyncLocation.Detect(folder).ShouldBeNull();
        OneDriveSyncLocation.Detect(Path.Combine(root, "no-onedrive")).ShouldBeNull();
    }

    [Fact]
    public void ICloudDrive_同期フォルダーはコンテナのフォルダーのsyncで_コンテナが無ければ作らない()
    {
        var drive = Path.Combine(root, "iCloudDrive");
        var container = Path.Combine(drive, "iCloud~com~systemazmax~KotoList");
        ICloudDriveSyncLocation.Detect(null).Issue.ShouldBe(SyncOutcomeKind.ICloudDriveNotFound);
        ICloudDriveSyncLocation.Detect(root).Issue.ShouldBe(SyncOutcomeKind.ICloudDriveNotFound);

        Directory.CreateDirectory(drive);
        ICloudDriveSyncLocation.Detect(root).ShouldBe(SyncLocation.Unavailable(SyncOutcomeKind.ICloudFolderNotFound));
        Directory.Exists(container).ShouldBeFalse();

        Directory.CreateDirectory(container);
        ICloudDriveSyncLocation.Detect(root).ShouldBe(SyncLocation.At(Path.Combine(container, "sync")));
    }
}
