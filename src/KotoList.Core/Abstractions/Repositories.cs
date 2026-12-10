using KotoList.Core.Models;

namespace KotoList.Core.Abstractions;

// リポジトリ（設計書 6 章）。実装は KotoList.Data.Local。
// 論理削除したレコードは、どのメソッドでも返さない。
// 保存時に CreatedAt / UpdatedAt は実装側で自動的に設定する。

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

    /// <summary>タイトル・メモ・ステップのタイトルを対象に、部分一致で検索する。</summary>
    Task<IReadOnlyList<TaskItem>> SearchAsync(string keyword, CancellationToken ct = default);

    Task<TaskItem?> GetAsync(Guid id, CancellationToken ct = default);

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
