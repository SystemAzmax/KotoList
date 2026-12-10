namespace KotoList.Core.Models;

/// <summary>
/// 全データ（論理削除していないリスト、タスク、ステップ）。エクスポート・インポートで使う（設計書 7.6）。
/// </summary>
public sealed record BackupSnapshot(
    IReadOnlyList<TaskList> Lists,
    IReadOnlyList<TaskItem> Tasks,
    IReadOnlyList<TaskStep> Steps);
