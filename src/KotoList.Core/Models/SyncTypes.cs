namespace KotoList.Core.Models;

/// <summary>同期先（同期の形式 2 章）。どこでも同じ形式のファイルを置き、違うのは場所だけ。設定画面の並びも、この値の順。</summary>
public enum SyncTarget
{
    /// <summary>同期していない。</summary>
    Off = 0,

    /// <summary>OneDrive（Windows では <c>%OneDrive%\Apps\KotoList\sync\</c>）。</summary>
    OneDrive = 1,

    /// <summary>iCloud Drive（Windows では iCloud for Windows が見せる、Apple 版のコンテナの中の <c>sync\</c>）。</summary>
    ICloudDrive = 2,
}

/// <summary>同期を始めるときの合わせ方（同期の形式 3.8）。</summary>
public enum SyncStartMode
{
    /// <summary>3.1 の決まりで合わせる（既定）。</summary>
    Merge,

    /// <summary>この端末のリストとタスクを捨て、同期先に合わせる。</summary>
    UseRemote,

    /// <summary>同期先のリストとタスクをすべて削除の記録にし、この端末のものを書く。</summary>
    UseLocal,
}

/// <summary>「ほかの端末で消された可能性がある」リストとタスクについて、利用者が選んだこと（同期の形式 3.9）。</summary>
public enum SyncPendingDecision
{
    /// <summary>すべてこの端末から消す（同期フォルダーには何も書かない）。</summary>
    DeleteAll,

    /// <summary>すべて同期フォルダーに書き戻す（更新日時を今、最後に変えた端末をこの端末にする）。</summary>
    RestoreAll,
}

/// <summary>同期の結果の種類（同期の形式 5 章）。</summary>
public enum SyncOutcomeKind
{
    /// <summary>同期した。</summary>
    Synced,

    /// <summary>同期をオンにしていない。</summary>
    Off,

    /// <summary>OneDrive が無い（<c>%OneDrive%</c> が無い）。</summary>
    OneDriveNotFound,

    /// <summary>iCloud Drive（iCloud for Windows）が無い。</summary>
    ICloudDriveNotFound,

    /// <summary>
    /// iCloud Drive に、ことリストのフォルダー（Apple 版のコンテナ）がまだ無い。Windows 版からは作らず、
    /// 先に Apple 版で iCloud Drive の同期をオンにしてもらう（同期の形式 2 章）。
    /// </summary>
    ICloudFolderNotFound,

    /// <summary>同期フォルダーの形式が新しい（アプリの更新が必要）。何も書いていない。</summary>
    NeedsAppUpdate,

    /// <summary>同期フォルダーがほかのアプリのもの。何も書いていない。</summary>
    NotKotoListFolder,

    /// <summary>はじめての同期で、端末の中と同期フォルダーの両方にデータがある（合わせ方を選んでもらう）。何も変えていない。</summary>
    StartModeRequired,

    /// <summary>読み書きに失敗した（次の同期でまたやる）。</summary>
    Failed,
}

/// <summary>同期を 1 回行うときの指定。</summary>
/// <param name="StartMode">はじめての同期の合わせ方（利用者が選んだもの）。ふだんの同期は null。</param>
/// <param name="PendingDecision">「消された可能性がある」ものについて利用者が選んだこと。選んでいなければ null。</param>
public sealed record SyncRequest(SyncStartMode? StartMode = null, SyncPendingDecision? PendingDecision = null);

/// <summary>はじめての同期の合わせ方を選んでもらうときに出す件数（同期の形式 3.8）。</summary>
/// <param name="LocalListCount">端末の中のリストの数。</param>
/// <param name="LocalTaskCount">端末の中のタスクの数。</param>
/// <param name="RemoteListCount">同期フォルダーのリストの数。</param>
/// <param name="RemoteTaskCount">同期フォルダーのタスクの数。</param>
public sealed record SyncStartPrompt(int LocalListCount, int LocalTaskCount, int RemoteListCount, int RemoteTaskCount);

/// <summary>「消された可能性がある」もののうち、1 つのリストに入っているもの（同期の形式 3.9）。</summary>
/// <param name="ListName">リストの名前。</param>
/// <param name="IsListPending">リストそのものも「消された可能性がある」か。</param>
/// <param name="TaskCount">そのリストの「消された可能性がある」タスクの数。</param>
public sealed record SyncPendingGroup(string ListName, bool IsListPending, int TaskCount);

/// <summary>「消された可能性がある」リストとタスクのまとめ（同期の形式 3.9）。</summary>
/// <param name="ListCount">リストの数。</param>
/// <param name="TaskCount">タスクの数。</param>
/// <param name="Groups">リストごとのまとめ（リストの並び順）。</param>
public sealed record SyncPendingSummary(int ListCount, int TaskCount, IReadOnlyList<SyncPendingGroup> Groups);

/// <summary>同期を 1 回行った結果。</summary>
public sealed record SyncOutcome(SyncOutcomeKind Kind)
{
    /// <summary>端末の中のリスト・タスクを変えたか（画面を読み込み直す）。</summary>
    public bool LocalDataChanged { get; init; }

    /// <summary>読めなかったファイルの数（飛ばして続けた）。</summary>
    public int UnreadableFileCount { get; init; }

    /// <summary>「消された可能性がある」もの。無ければ null。</summary>
    public SyncPendingSummary? Pending { get; init; }

    /// <summary><see cref="SyncOutcomeKind.StartModeRequired"/> のときの件数。</summary>
    public SyncStartPrompt? StartPrompt { get; init; }

    /// <summary>同期し終えた日時。同期していなければ null。</summary>
    public DateTimeOffset? SyncedAt { get; init; }
}

/// <summary>同期の設定と状態（設定画面に出す）。</summary>
/// <param name="Target">同期先。</param>
/// <param name="FolderPath">同期フォルダーの場所。同期していない、または同期先のフォルダーが無ければ null。</param>
/// <param name="LastSyncedAt">最後に同期した日時。</param>
public sealed record SyncSettings(SyncTarget Target, string? FolderPath, DateTimeOffset? LastSyncedAt)
{
    /// <summary>同期をオンにしているか。</summary>
    public bool IsEnabled => Target != SyncTarget.Off;
}

/// <summary>同期のアドオン（買い切り）のライセンスの状態（設計書 10.2）。</summary>
public enum SyncLicenseState
{
    /// <summary>購入している。</summary>
    Licensed,

    /// <summary>購入していない（返金などで無くなったときも含む）。</summary>
    NotLicensed,

    /// <summary>確かめられなかった（ストアにつながらないなど）。すでに同期している人の同期は止めない。</summary>
    Unknown,
}

/// <summary>同期のアドオンを購入した結果。</summary>
public enum SyncPurchaseResult
{
    /// <summary>購入した。</summary>
    Succeeded,

    /// <summary>すでに購入していた。</summary>
    AlreadyPurchased,

    /// <summary>利用者がやめた。</summary>
    Canceled,

    /// <summary>ストアにつながらなかった。</summary>
    NetworkError,

    /// <summary>そのほかの理由で購入できなかった。</summary>
    Failed,
}
