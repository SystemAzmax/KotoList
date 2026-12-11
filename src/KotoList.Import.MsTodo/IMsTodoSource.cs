using Microsoft.Graph.Models;

namespace KotoList.Import.MsTodo;

/// <summary>
/// To Do のデータの読み取り。テストで差し替えられるよう、通信部分をここに分ける（設計書 12 章）。
/// </summary>
public interface IMsTodoSource
{
    /// <summary>すべてのリスト（ページングをたどって全件）。</summary>
    Task<IReadOnlyList<TodoTaskList>> GetListsAsync(CancellationToken ct = default);

    /// <summary>リストのタスク（ステップ＝checklistItems を含む。ページングをたどって全件）。</summary>
    /// <param name="filter">未完了と完了済みのどちらを読むか。</param>
    /// <param name="pageLoaded">ページを 1 つ読むごとに、そのページで読んだタスクの数を知らせる。</param>
    Task<IReadOnlyList<TodoTask>> GetTasksAsync(
        string listId,
        MsTodoTaskFilter filter,
        IProgress<int>? pageLoaded = null,
        CancellationToken ct = default);
}

/// <summary>読むタスクの種類。</summary>
public enum MsTodoTaskFilter
{
    /// <summary>未完了のタスク。</summary>
    Open,

    /// <summary>完了済みのタスク。</summary>
    Completed,
}
