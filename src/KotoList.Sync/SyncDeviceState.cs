namespace KotoList.Sync;

/// <summary>同期先。</summary>
public enum SyncTarget
{
    /// <summary>同期していない。</summary>
    Off,

    /// <summary>OneDrive（Windows では <c>%OneDrive%\Apps\KotoList\sync\</c>）。</summary>
    OneDrive,
}

/// <summary>
/// 端末の中に覚えておく、同期のための値（同期の形式 2.5、2.6）。同期フォルダーには書かない。
/// バックアップで別の PC に移らないよう、データベースとは別のファイルに置く（<see cref="SyncDeviceStateStore"/>）。
/// </summary>
public sealed class SyncDeviceState
{
    /// <summary>この端末の ID（ファイルの <c>updatedBy</c> に書く）。</summary>
    public required Guid DeviceId { get; init; }

    /// <summary>同期先。</summary>
    public SyncTarget Target { get; set; }

    /// <summary>最後に同期したときに、同期フォルダーにあったリストの ID（削除の記録と、読めなかったファイルも含む）。</summary>
    public HashSet<Guid> SeenListIds { get; set; } = [];

    /// <summary>最後に同期したときに、同期フォルダーにあったタスクの ID（削除の記録と、読めなかったファイルも含む）。</summary>
    public HashSet<Guid> SeenTaskIds { get; set; } = [];

    /// <summary>「ほかの端末で消された可能性がある」として、利用者がまだ選んでいないリストの ID（同期の形式 3.9）。</summary>
    public HashSet<Guid> PendingListIds { get; set; } = [];

    /// <summary>「ほかの端末で消された可能性がある」として、利用者がまだ選んでいないタスクの ID（同期の形式 3.9）。</summary>
    public HashSet<Guid> PendingTaskIds { get; set; } = [];

    /// <summary>最後に同期した日時。まだ同期していなければ null。</summary>
    public DateTimeOffset? LastSyncedAt { get; set; }

    /// <summary>
    /// 次の同期を「この端末のデータを使う」として行うか（同期しているときにバックアップを読み込んだあと。同期の形式 3.8）。
    /// </summary>
    public bool UseLocalDataOnNextSync { get; set; }

    /// <summary>新しい端末の ID で、同期していない状態を作る。</summary>
    public static SyncDeviceState CreateNew() => new() { DeviceId = Guid.NewGuid() };

    /// <summary>
    /// 前の同期で覚えたことを忘れる（同期先を変えたとき。同期の形式 3.3 の「始め方」からやり直すため）。
    /// 端末の ID と同期先は変えない。
    /// </summary>
    public void ResetBookkeeping()
    {
        SeenListIds = [];
        SeenTaskIds = [];
        PendingListIds = [];
        PendingTaskIds = [];
        LastSyncedAt = null;
        UseLocalDataOnNextSync = false;
    }
}

/// <summary>端末の中に覚えておく、同期のための値の読み書き。</summary>
public interface ISyncDeviceStateStore
{
    /// <summary>
    /// 覚えている値を読む。無い・読めない・別の PC から移ってきたときは、新しい端末の ID で作り直して保存する。
    /// </summary>
    Task<SyncDeviceState> LoadAsync(CancellationToken ct = default);

    /// <summary>値を保存する。</summary>
    Task SaveAsync(SyncDeviceState state, CancellationToken ct = default);
}
