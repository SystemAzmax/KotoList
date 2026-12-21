namespace KotoList.Sync;

/// <summary>
/// Windows の OneDrive の中の、同期フォルダーの場所（同期の形式 2 章）。
/// 同期フォルダーは <c>%OneDrive%\Apps\KotoList\sync\</c>。名前が違うフォルダー（「sync 2」など）は使わない。
/// </summary>
public static class OneDriveSyncLocation
{
    /// <summary>OneDrive のフォルダーを示す環境変数の名前。</summary>
    public const string OneDriveEnvironmentVariable = "OneDrive";

    /// <summary>同期フォルダーの名前。</summary>
    public const string SyncFolderName = "sync";

    /// <summary>OneDrive の中の、アプリのフォルダー（iOS 版が Graph で使うアプリ専用フォルダーと同じ場所）。</summary>
    private static readonly string AppFolderRelativePath = Path.Combine("Apps", "KotoList");

    /// <summary>この PC の OneDrive の中の、同期フォルダーのパスを求める（まだ無くてもよい）。</summary>
    /// <returns>OneDrive が無いときは null。</returns>
    public static string? Detect() =>
        Detect(Environment.GetEnvironmentVariable(OneDriveEnvironmentVariable));

    /// <summary>OneDrive のフォルダーから、同期フォルダーのパスを求める。</summary>
    /// <param name="oneDriveFolder">OneDrive のフォルダー（<c>%OneDrive%</c> の値）。</param>
    /// <returns>OneDrive のフォルダーが無いときは null。</returns>
    public static string? Detect(string? oneDriveFolder) =>
        string.IsNullOrWhiteSpace(oneDriveFolder) || !Directory.Exists(oneDriveFolder)
            ? null
            : Path.Combine(oneDriveFolder, AppFolderRelativePath, SyncFolderName);
}
