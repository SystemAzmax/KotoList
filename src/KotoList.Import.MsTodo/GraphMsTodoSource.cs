using Microsoft.Graph;
using Microsoft.Graph.Models;

namespace KotoList.Import.MsTodo;

/// <summary>
/// Microsoft Graph の To Do タスク API で読み取る <see cref="IMsTodoSource"/>。
/// スロットリング（429）は Graph SDK の既定の再試行ハンドラーが Retry-After に従って再試行する。
/// </summary>
public sealed class GraphMsTodoSource(GraphServiceClient graph) : IMsTodoSource
{
    public async Task<IReadOnlyList<TodoTaskList>> GetListsAsync(CancellationToken ct = default)
    {
        var result = new List<TodoTaskList>();
        var page = await graph.Me.Todo.Lists.GetAsync(cancellationToken: ct).ConfigureAwait(false);

        while (page is not null)
        {
            result.AddRange(page.Value ?? []);
            if (string.IsNullOrEmpty(page.OdataNextLink))
            {
                break;
            }

            page = await graph.Me.Todo.Lists.WithUrl(page.OdataNextLink).GetAsync(cancellationToken: ct).ConfigureAwait(false);
        }

        return result;
    }

    public async Task<IReadOnlyList<TodoTask>> GetTasksAsync(string listId, CancellationToken ct = default)
    {
        var tasks = graph.Me.Todo.Lists[listId].Tasks;
        var result = new List<TodoTask>();
        var page = await tasks.GetAsync(r => r.QueryParameters.Expand = ["checklistItems"], ct).ConfigureAwait(false);

        while (page is not null)
        {
            result.AddRange(page.Value ?? []);
            if (string.IsNullOrEmpty(page.OdataNextLink))
            {
                break;
            }

            page = await tasks.WithUrl(page.OdataNextLink).GetAsync(cancellationToken: ct).ConfigureAwait(false);
        }

        return result;
    }
}
