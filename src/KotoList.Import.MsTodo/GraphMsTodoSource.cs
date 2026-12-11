using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Models.ODataErrors;

namespace KotoList.Import.MsTodo;

/// <summary>
/// Microsoft Graph の To Do タスク API で読み取る <see cref="IMsTodoSource"/>。
/// スロットリング（429）は Graph SDK の既定の再試行ハンドラーが Retry-After に従って再試行する。
/// </summary>
public sealed class GraphMsTodoSource(GraphServiceClient graph) : IMsTodoSource
{
    /// <summary>
    /// 1 回の問い合わせで求めるタスクの数。既定の数は資料に無く、完了済みが数千件あると問い合わせの回数が多くなるため指定する。
    /// </summary>
    private const int TaskPageSize = 100;

    // 件数や条件の指定を断られた（400）ら、以後は指定せずに全件を読み、ここで絞り込む
    private volatile bool queryOptionsRejected;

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

    public async Task<IReadOnlyList<TodoTask>> GetTasksAsync(
        string listId,
        MsTodoTaskFilter filter,
        IProgress<int>? pageLoaded = null,
        CancellationToken ct = default)
    {
        var tasks = graph.Me.Todo.Lists[listId].Tasks;
        var result = new List<TodoTask>();
        var filterOnServer = !queryOptionsRejected;
        TodoTaskCollectionResponse? page;
        try
        {
            page = await tasks.GetAsync(r =>
            {
                r.QueryParameters.Expand = ["checklistItems"];
                if (filterOnServer)
                {
                    r.QueryParameters.Top = TaskPageSize;
                    r.QueryParameters.Filter = filter == MsTodoTaskFilter.Completed
                        ? "status eq 'completed'"
                        : "status ne 'completed'";
                }
            }, ct).ConfigureAwait(false);
        }
        catch (ODataError ex) when (ex.ResponseStatusCode == 400 && filterOnServer)
        {
            queryOptionsRejected = true;
            filterOnServer = false;
            page = await tasks.GetAsync(r => r.QueryParameters.Expand = ["checklistItems"], ct).ConfigureAwait(false);
        }

        while (page is not null)
        {
            var values = page.Value ?? [];
            result.AddRange(filterOnServer ? values : values.Where(t => Matches(t, filter)));
            pageLoaded?.Report(values.Count);
            if (string.IsNullOrEmpty(page.OdataNextLink))
            {
                break;
            }

            // 次のページの URL には、最初に指定した条件（件数、展開）が含まれている
            page = await tasks.WithUrl(page.OdataNextLink).GetAsync(cancellationToken: ct).ConfigureAwait(false);
        }

        return result;
    }

    private static bool Matches(TodoTask task, MsTodoTaskFilter filter) =>
        (task.Status == Microsoft.Graph.Models.TaskStatus.Completed) == (filter == MsTodoTaskFilter.Completed);
}
