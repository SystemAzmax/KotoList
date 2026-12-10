using Microsoft.Graph.Models;

namespace KotoList.Import.MsTodo;

/// <summary>
/// To Do のデータの読み取り。テストで差し替えられるよう、通信部分をここに分ける（設計書 12 章）。
/// </summary>
public interface IMsTodoSource
{
    /// <summary>すべてのリスト（ページングをたどって全件）。</summary>
    Task<IReadOnlyList<TodoTaskList>> GetListsAsync(CancellationToken ct = default);

    /// <summary>リストのすべてのタスク（ステップ＝checklistItems を含む）。</summary>
    Task<IReadOnlyList<TodoTask>> GetTasksAsync(string listId, CancellationToken ct = default);
}
