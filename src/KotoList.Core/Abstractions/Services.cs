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

/// <summary>
/// アプリの設定（設計書 7.7）。実装は WinUI 側（パッケージのローカル設定）。
/// 値は設定したときにすぐ保存する。
/// </summary>
public interface IAppSettings
{
    /// <summary>テーマ。</summary>
    AppTheme Theme { get; set; }

    /// <summary>
    /// 表示の言語（<see cref="AppDisplayLanguage.Choices"/> のどれか）。Windows の設定に合わせるときは null。
    /// 反映はアプリを起動し直したとき。
    /// </summary>
    string? DisplayLanguage { get; set; }

    /// <summary>
    /// 起動時に表示するリスト。スマートリストは種類の名前（例: <c>MyDay</c>）、ユーザーのリストは ID。
    /// null、または見つからないときは「今日の予定」を表示する。
    /// </summary>
    string? StartupListKey { get; set; }

    /// <summary>タスクを完了したときに効果音を鳴らすか。</summary>
    bool PlayCompletionSound { get; set; }

    /// <summary>
    /// チェックを入れたタスクを、すぐに完了済みに移すか。false（既定）のときは、
    /// 「完了したタスクを片付ける」を押すまで、その場に残す（繰り返しのタスクは常にすぐ移す）。
    /// </summary>
    bool MoveCompletedTasksImmediately { get; set; }

    /// <summary>
    /// 「To Do から取り込む」への案内を出すか（設計書 8 章：初回起動時の導線）。
    /// 案内を閉じたときと、取り込んだときに false にする。
    /// </summary>
    bool ShowImportSuggestion { get; set; }
}

/// <summary>効果音。実装は WinUI 側。</summary>
public interface ISoundEffects
{
    /// <summary>タスクを完了したときの音を鳴らす。</summary>
    void PlayTaskCompleted();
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
