using KotoList.Core.Models;

namespace KotoList.Sync;

/// <summary>同期先から求めた、同期フォルダーの場所か、使えないわけ。</summary>
public sealed record SyncLocation
{
    private SyncLocation(string? folderPath, SyncOutcomeKind? issue)
    {
        FolderPath = folderPath;
        Issue = issue;
    }

    /// <summary>同期フォルダーのパス（まだ無くてもよい）。使えなければ null。</summary>
    public string? FolderPath { get; }

    /// <summary>使えないわけ。使えるときは null。</summary>
    public SyncOutcomeKind? Issue { get; }

    /// <summary>使える場所。</summary>
    public static SyncLocation At(string folderPath) => new(folderPath, null);

    /// <summary>使えないわけ。</summary>
    public static SyncLocation Unavailable(SyncOutcomeKind issue) => new(null, issue);

    /// <summary>
    /// この PC の、同期先の同期フォルダーの場所を求める。フォルダーは後からできることがあるので、同期のたびに呼ぶ。
    /// </summary>
    /// <param name="target">同期先。</param>
    public static SyncLocation Detect(SyncTarget target) => target switch
    {
        SyncTarget.OneDrive => OneDriveSyncLocation.Detect() is { } path
            ? At(path)
            : Unavailable(SyncOutcomeKind.OneDriveNotFound),
        SyncTarget.ICloudDrive => ICloudDriveSyncLocation.Detect(),
        _ => Unavailable(SyncOutcomeKind.Off),
    };
}
