using KotoList.Core.Models;

namespace KotoList.Sync;

/// <summary>
/// iCloud for Windows が作る iCloud Drive の中の、同期フォルダーの場所（同期の形式 2 章）。
/// iCloud for Windows は Apple 版の iCloud のコンテナを、コンテナの ID の <c>.</c> を <c>~</c> に変えた名前のフォルダーで見せ、
/// コンテナの <c>Documents/</c> の中身をそのすぐ中に置く。かんたんルーレットの <c>ICloudDriveSyncLocation</c> を元にした。
/// </summary>
public static class ICloudDriveSyncLocation
{
    /// <summary>iCloud Drive のフォルダーの名前（ユーザーのフォルダーの中）。</summary>
    public const string DriveFolderName = "iCloudDrive";

    /// <summary>Apple 版のコンテナ（<c>iCloud.com.systemazmax.KotoList</c>）を見せるフォルダーの名前。</summary>
    public const string ContainerFolderName = "iCloud~com~systemazmax~KotoList";

    /// <summary>この PC の iCloud Drive の中の、同期フォルダーの場所を求める。フォルダーは作らない。</summary>
    public static SyncLocation Detect() =>
        Detect(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>
    /// ユーザーのフォルダーから、同期フォルダーの場所を求める。コンテナのフォルダーは Apple のアプリのものなので、
    /// 無ければ作らずに、使えないわけを返す（その中の <c>sync</c> は、まだ無くてもよい）。
    /// </summary>
    /// <param name="userProfileFolder">ユーザーのフォルダー（<c>%USERPROFILE%</c>）。</param>
    public static SyncLocation Detect(string? userProfileFolder)
    {
        if (string.IsNullOrWhiteSpace(userProfileFolder))
        {
            return SyncLocation.Unavailable(SyncOutcomeKind.ICloudDriveNotFound);
        }

        var drive = Path.Combine(userProfileFolder, DriveFolderName);
        if (!Directory.Exists(drive))
        {
            return SyncLocation.Unavailable(SyncOutcomeKind.ICloudDriveNotFound);
        }

        var container = Path.Combine(drive, ContainerFolderName);
        return Directory.Exists(container)
            ? SyncLocation.At(Path.Combine(container, OneDriveSyncLocation.SyncFolderName))
            : SyncLocation.Unavailable(SyncOutcomeKind.ICloudFolderNotFound);
    }
}
