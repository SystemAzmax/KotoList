using System.Diagnostics;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using ModelContextProtocol;

namespace KotoList.Mcp.Tools;

/// <summary>読むツールと書くツールで共通の処理。</summary>
public sealed class ToolContext(
    ILocalDatabaseReadiness database,
    ITaskListRepository lists,
    ITaskItemRepository items,
    ITaskStepRepository steps,
    IClock clock)
{
    /// <summary>サーバーを動かしたままアプリが更新されることもあるので、ツールが呼ばれるたびに確かめる。</summary>
    public async Task EnsureReadyAsync(CancellationToken ct)
    {
        if (!await database.IsReadyAsync(ct).ConfigureAwait(false))
        {
            throw new McpException(Messages.DatabaseNotReady);
        }
    }

    /// <summary>1 件のタスクのすべての項目を読む。</summary>
    public async Task<TaskDetail> GetDetailAsync(Guid taskId, CancellationToken ct)
    {
        var item = await items.GetAsync(taskId, ct).ConfigureAwait(false)
            ?? throw new McpException(Messages.TaskNotFound);
        var list = await lists.GetAsync(item.ListId, ct).ConfigureAwait(false);
        var itemSteps = await steps.GetByTaskAsync(taskId, ct).ConfigureAwait(false);
        return new(
            item.Id,
            item.ListId,
            list?.Name,
            item.Title,
            item.Note,
            item.DueDate,
            item.ReminderAt?.ToLocalTime(),
            item.Recurrence is { } rule ? RecurrenceInfo.From(rule) : null,
            item.IsImportant,
            item.MyDayDate == clock.Today,
            item.IsCompleted,
            TaskSummary.StaysInPlaceOrNull(item),
            item.CompletedAt?.ToLocalTime(),
            item.CreatedAt.ToLocalTime(),
            item.UpdatedAt.ToLocalTime(),
            [.. itemSteps.Select(s => new StepInfo(s.Id, s.Title, s.IsCompleted))]);
    }

    /// <summary>リストごとの、未完了のタスクの件数。</summary>
    public async Task<Dictionary<Guid, int>> CountOpenTasksAsync(CancellationToken ct) =>
        (await items.GetSmartListAsync(SmartListKind.All, clock.Today, ct).ConfigureAwait(false))
            .Where(t => !t.IsCompleted)
            .CountBy(t => t.ListId)
            .ToDictionary();

    /// <summary>題名、リストの名前、検索する文字の長さの上限。</summary>
    public const int MaximumTextLength = 500;

    /// <summary>とても長い文で一覧が重くなったり、同期のファイルが大きくなったりしないように、長さを確かめる。</summary>
    public static void CheckLength(string? text, int maximum)
    {
        if (text?.Length > maximum)
        {
            throw new McpException(Messages.TextTooLong(maximum));
        }
    }

    public static long ElapsedMs(long started) => (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
}
