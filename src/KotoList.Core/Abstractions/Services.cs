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

/// <summary>
/// 同期を使えるかの判定と購入（設計書 10.2）。
/// Windows 版は同期が無料なので、常に「購入済み」と答える <c>FreeEntitlementService</c> を使う。
/// 将来の iOS 版で、App Store の実装を足して使う。
/// </summary>
public interface IEntitlementService
{
    /// <summary>同期のライセンスを確かめる。オフラインでも、OS が持っているライセンスの情報で答える。</summary>
    Task<SyncLicenseState> GetSyncLicenseAsync();

    /// <summary>同期を購入する（ストアの購入の画面を出す）。</summary>
    Task<SyncPurchaseResult> PurchaseSyncAsync();
}

/// <summary>
/// AI 連携（MCP サーバー）の書くツールを使えるかの判定と購入。読むツールは、この判定を通さない。
/// アプリと MCP サーバーの別々のプロセスで使うので、状態を覚えず、呼ばれるたびに確かめる。
/// </summary>
public interface IAiToolsEntitlement
{
    /// <summary>書くツールを使えるかを確かめる。オフラインでも、OS が持っているライセンスの情報で答える。</summary>
    Task<AiToolsLicenseState> GetLicenseAsync();

    /// <summary>購入する（ストアの購入の画面を出す）。ウィンドウのあるアプリの側だけで呼ぶ。</summary>
    Task<AiToolsPurchaseResult> PurchaseAsync();
}

/// <summary>
/// 端末間の同期（同期の形式 3 章。実装は KotoList.Sync の <c>SyncService</c>）。
/// 同期は同時に 1 つだけ行う（重なって呼ばれたら、前のものが終わるのを待つ）。
/// </summary>
public interface ISyncService
{
    /// <summary>同期の設定と状態を返す。</summary>
    Task<SyncSettings> GetSettingsAsync(CancellationToken ct = default);

    /// <summary>
    /// 同期をオンにする、または同期先を変える。前の同期で覚えたことは忘れ、はじめての同期として始める（同期の形式 3.8）。
    /// すでにその同期先で同期していれば何もしない。端末の中のデータと、前の同期先のファイルはそのまま残す。同期そのものは行わない。
    /// </summary>
    /// <param name="target">同期先（<see cref="SyncTarget.Off"/> 以外）。</param>
    Task EnableAsync(SyncTarget target, CancellationToken ct = default);

    /// <summary>同期をオフにする。端末の中のデータと同期フォルダーのファイルはそのまま残す。</summary>
    Task DisableAsync(CancellationToken ct = default);

    /// <summary>
    /// 次の同期を「この端末のデータを使う」として行うようにする（同期しているときにバックアップを読み込んだあと。同期の形式 3.8）。
    /// 同期をオンにしていなければ何もしない。
    /// </summary>
    Task UseLocalDataOnNextSyncAsync(CancellationToken ct = default);

    /// <summary>同期を 1 回行う。失敗しても例外にせず、結果の種類で返す（取り消したときだけ例外）。</summary>
    Task<SyncOutcome> SyncAsync(SyncRequest request, CancellationToken ct = default);
}

/// <summary>
/// 端末の中のデータを変える処理を、1 つずつ順に行うための門（実装は <see cref="Services.TaskService"/>）。
/// 同期で受け取った変更を保存するときに、利用者の操作と重ならないようにする（重なると、後から保存したほうが先の変更を上書きするため）。
/// </summary>
public interface ILocalChangeGate
{
    /// <summary>ほかの変更が終わるのを待ってから <paramref name="action"/> を行う。</summary>
    Task<T> RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken ct = default);
}
