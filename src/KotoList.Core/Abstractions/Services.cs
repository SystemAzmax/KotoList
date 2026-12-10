using KotoList.Core.Models;

namespace KotoList.Core.Abstractions;

/// <summary>
/// 現在時刻。テストで固定できるよう、<see cref="DateTimeOffset.Now"/> を直接使わずにこれを通す（設計書 5.1）。
/// </summary>
public interface IClock
{
    /// <summary>現在時刻（UTC）。</summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>今日の日付（ローカルのタイムゾーン基準）。</summary>
    DateOnly Today { get; }
}

/// <summary>リマインダー通知の予約。実装は WinUI 側（Windows のトースト通知）。</summary>
public interface IReminderScheduler
{
    /// <summary>タスクのリマインダーを予約する。既に予約があれば置き換える。</summary>
    Task ScheduleAsync(TaskItem item);

    /// <summary>タスクのリマインダーの予約を取り消す。</summary>
    Task CancelAsync(Guid taskId);

    /// <summary>すべて予約し直す（起動時・取り込み後）。</summary>
    Task RescheduleAllAsync(IEnumerable<TaskItem> items);
}

/// <summary>有料機能を使えるかの判定。v1 では常に「無料」を返す。</summary>
public interface IEntitlementService
{
    /// <summary>同期のサブスクリプションを持っているか。</summary>
    Task<bool> HasSyncSubscriptionAsync();
}

/// <summary>端末間の同期（v2 で実装。KotoList.Sync）。</summary>
public interface ISyncService
{
    Task SyncAsync(CancellationToken ct = default);
}
