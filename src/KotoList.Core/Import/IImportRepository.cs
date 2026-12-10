using KotoList.Core.Models;

namespace KotoList.Core.Import;

/// <summary>取り込んだデータの読み書き（設計書 9 章）。実装は KotoList.Data.Local。</summary>
public interface IImportRepository
{
    /// <summary>取り込み元から取り込んだリストを返す（論理削除したものを除く）。</summary>
    Task<IReadOnlyList<TaskList>> GetListsBySourceAsync(string source, CancellationToken ct = default);

    /// <summary>取り込み元から取り込んだタスクを返す（論理削除したものを除く。完了済みを含む）。</summary>
    Task<IReadOnlyList<TaskItem>> GetTasksBySourceAsync(string source, CancellationToken ct = default);

    /// <summary>
    /// まとめて保存する（1 つのトランザクションで行い、途中で失敗したら何も変えない）。
    /// リストとタスクは、同じ ID があれば上書きし、無ければ追加する。
    /// </summary>
    Task SaveAsync(ImportBatch batch, CancellationToken ct = default);
}

/// <summary>まとめて保存する、取り込んだデータ。</summary>
/// <param name="Lists">追加するリスト。</param>
/// <param name="Tasks">追加または上書きするタスク。</param>
/// <param name="Steps">追加するステップ。</param>
/// <param name="ReplaceStepsOfTaskIds">ステップを置き換えるタスク（上書きしたタスク）。今のステップを論理削除してから <paramref name="Steps"/> を追加する。</param>
public sealed record ImportBatch(
    IReadOnlyList<TaskList> Lists,
    IReadOnlyList<TaskItem> Tasks,
    IReadOnlyList<TaskStep> Steps,
    IReadOnlyCollection<Guid> ReplaceStepsOfTaskIds);
