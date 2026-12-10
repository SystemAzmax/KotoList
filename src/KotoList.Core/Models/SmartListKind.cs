namespace KotoList.Core.Models;

/// <summary>
/// スマートリストの種類（設計書 5.4）。保存せず、条件で算出する。
/// 条件は <see cref="Domain.SmartListRules"/> にある。
/// </summary>
public enum SmartListKind
{
    /// <summary>今日の予定。</summary>
    MyDay = 0,

    /// <summary>重要。</summary>
    Important = 1,

    /// <summary>予定（期限あり）。</summary>
    Planned = 2,

    /// <summary>すべて（未完了）。</summary>
    All = 3,

    /// <summary>完了済み。</summary>
    Completed = 4,
}

/// <summary><see cref="TaskItem.Source"/> に入れる値。</summary>
public static class TaskSources
{
    /// <summary>Microsoft To Do から取り込んだタスク。</summary>
    public const string MicrosoftToDo = "mstodo";
}
