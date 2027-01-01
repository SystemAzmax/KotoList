using KotoList.Core.Models;

namespace KotoList.Core.Abstractions;

// リポジトリ（設計書 6 章）。実装は KotoList.Data.Local。
// 論理削除したレコードは、どのメソッドでも返さない（ISyncRepository を除く）。
// 保存時に CreatedAt / UpdatedAt / UpdatedBy は実装側で自動的に設定する（ISyncRepository を除く）。
// ステップを保存・削除すると、親のタスクの UpdatedAt も変わる（同期ではステップをタスクと一緒に扱うため）。

/// <summary>
/// データベースを、このバージョンのコードで使えるかを確かめる（MCP サーバー用。アプリは起動時に自分で最新の形にする）。
/// </summary>
public interface ILocalDatabaseReadiness
{
    /// <summary>
    /// データベースのファイルがあり、形（マイグレーション）がこのバージョンと同じか。
    /// 確かめるだけで、ファイルを作ったり、形を変えたりしない。
    /// </summary>
    Task<bool> IsReadyAsync(CancellationToken ct = default);
}

/// <summary>リストのリポジトリ。</summary>
public interface ITaskListRepository
{
    /// <summary>すべてのリストを、並び順（SortKey）で返す。</summary>
    Task<IReadOnlyList<TaskList>> GetAllAsync(CancellationToken ct = default);

    Task<TaskList?> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>無ければ追加し、あれば更新する。</summary>
    Task UpsertAsync(TaskList list, CancellationToken ct = default);

    /// <summary>論理削除する。配下のタスクとステップも論理削除する。</summary>
    Task SoftDeleteAsync(Guid id, CancellationToken ct = default);
}

/// <summary>タスクのリポジトリ。</summary>
public interface ITaskItemRepository
{
    /// <summary>リストのタスクを、並び順（SortKey）で返す。完了済みも含む。</summary>
    Task<IReadOnlyList<TaskItem>> GetByListAsync(Guid listId, CancellationToken ct = default);

    /// <summary>スマートリストのタスクを返す。条件は <see cref="Domain.SmartListRules"/>。</summary>
    Task<IReadOnlyList<TaskItem>> GetSmartListAsync(SmartListKind kind, DateOnly today, CancellationToken ct = default);

    /// <summary>タイトル・メモ・ステップのタイトルを対象に、部分一致で検索する（半角の英字の大文字と小文字は区別しない）。</summary>
    Task<IReadOnlyList<TaskItem>> SearchAsync(string keyword, CancellationToken ct = default);

    Task<TaskItem?> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>完了にして、一覧のその場に残しているタスク（<see cref="TaskItem.StaysInPlace"/>）を、すべてのリストから返す。</summary>
    Task<IReadOnlyList<TaskItem>> GetStayingInPlaceAsync(CancellationToken ct = default);

    /// <summary>新しいタスクとステップを、1 つのトランザクションで追加する。</summary>
    Task AddWithStepsAsync(TaskItem item, IReadOnlyList<TaskStep> steps, CancellationToken ct = default);

    /// <summary>
    /// 完了にした繰り返しのタスクと、次の回とそのステップを、1 つのトランザクションで保存する
    /// （次の回は、論理削除済みなら上書きして戻す）。
    /// </summary>
    Task SaveWithNextOccurrenceAsync(
        TaskItem completed, TaskItem next, IReadOnlyList<TaskStep> nextSteps, CancellationToken ct = default);

    /// <summary>無ければ追加し、あれば更新する。</summary>
    Task UpsertAsync(TaskItem item, CancellationToken ct = default);

    /// <summary>論理削除する。配下のステップも論理削除する。</summary>
    Task SoftDeleteAsync(Guid id, CancellationToken ct = default);
}

/// <summary>ステップのリポジトリ。</summary>
public interface ITaskStepRepository
{
    /// <summary>タスクのステップを、並び順（SortKey）で返す。</summary>
    Task<IReadOnlyList<TaskStep>> GetByTaskAsync(Guid taskId, CancellationToken ct = default);

    Task<TaskStep?> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>無ければ追加し、あれば更新する。</summary>
    Task UpsertAsync(TaskStep step, CancellationToken ct = default);

    Task SoftDeleteAsync(Guid id, CancellationToken ct = default);
}

/// <summary>全データの読み書き（エクスポート・インポート。設計書 7.6）。</summary>
public interface IBackupRepository
{
    /// <summary>論理削除していない、すべてのリスト、タスク、ステップを返す。</summary>
    Task<BackupSnapshot> ReadAllAsync(CancellationToken ct = default);

    /// <summary>
    /// 今のデータをすべて論理削除し、<paramref name="snapshot"/> のデータに置き換える。
    /// 途中で失敗したら何も変えない（1 つのトランザクションで行う）。
    /// 同じ ID のレコードがあれば、それを上書きして復活させる。作成日時は <paramref name="snapshot"/> の値を残す。
    /// </summary>
    Task ReplaceAllAsync(BackupSnapshot snapshot, CancellationToken ct = default);
}

/// <summary>
/// 同期のための読み書き（同期の形式 3 章）。ほかのリポジトリと違い、論理削除したもの（削除の記録）も扱い、
/// 保存するときに作成日時・更新日時・最後に変えた端末を書き換えない。
/// </summary>
public interface ISyncRepository
{
    /// <summary>
    /// すべてのリストとタスクを返す。論理削除したものも含む。
    /// タスクのステップは論理削除していないものだけ（論理削除したタスクなら空）。
    /// </summary>
    Task<SyncSnapshot> ReadAllAsync(CancellationToken ct = default);

    /// <summary>
    /// ほかの端末から受け取ったリストとタスクを、値のまま保存する（1 つのトランザクションで行う）。
    /// 作成日時・更新日時・最後に変えた端末・論理削除の状態は、渡した値をそのまま保存する。
    /// タスクのステップは、渡したステップに置き換える（無くなったステップは消す）。ステップの更新日時はタスクに合わせる。
    /// </summary>
    /// <remarks>タスクの <see cref="TaskItem.ListId"/> のリストは、端末の中か <paramref name="lists"/> に無ければならない。</remarks>
    Task ApplyAsync(IReadOnlyList<TaskList> lists, IReadOnlyList<SyncTaskRecord> tasks, CancellationToken ct = default);

    /// <summary>
    /// 削除の記録を、データベースから消す（削除から 90 日たったもの。同期の形式 2.4）。
    /// 論理削除していないものは消さない。まだタスクが属しているリストも消さない。
    /// </summary>
    Task PurgeAsync(IReadOnlyCollection<Guid> listIds, IReadOnlyCollection<Guid> taskIds, CancellationToken ct = default);
}
