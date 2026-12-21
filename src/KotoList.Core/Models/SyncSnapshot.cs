namespace KotoList.Core.Models;

/// <summary>
/// 同期で 1 件として扱うタスク（同期の形式 2.3）。タスクと、その論理削除していないステップ。
/// </summary>
/// <param name="Task">タスク（削除の記録のこともある）。</param>
/// <param name="Steps">ステップ（並び順は問わない）。削除の記録なら空。</param>
public sealed record SyncTaskRecord(TaskItem Task, IReadOnlyList<TaskStep> Steps);

/// <summary>
/// 同期のために読んだ、端末の中のすべてのリストとタスク。論理削除したもの（削除の記録）も含む。
/// </summary>
public sealed record SyncSnapshot(
    IReadOnlyList<TaskList> Lists,
    IReadOnlyList<SyncTaskRecord> Tasks);
