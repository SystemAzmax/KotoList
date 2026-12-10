using KotoList.Core.Abstractions;
using KotoList.Core.Domain;
using KotoList.Core.Models;

namespace KotoList.Core.Services;

/// <summary>
/// リストとタスクの操作（ドメインの操作をまとめたもの。設計書 6 章）。
/// ViewModel からはリポジトリを直接書き換えず、このサービスを呼ぶ。
/// </summary>
public sealed class TaskService(
    ITaskListRepository lists,
    ITaskItemRepository items,
    ITaskStepRepository steps,
    IReminderScheduler reminders,
    IClock clock)
{
    // ---- リスト ----

    /// <summary>既定のリストを返す。無ければ作る。</summary>
    /// <param name="defaultName">作るときのリスト名（表示言語に合わせて UI 側で決める）。</param>
    public async Task<TaskList> EnsureDefaultListAsync(string defaultName, CancellationToken ct = default)
    {
        var all = await lists.GetAllAsync(ct).ConfigureAwait(false);
        var existing = all.FirstOrDefault(l => l.IsDefault);
        if (existing is not null)
        {
            return existing;
        }

        var list = new TaskList
        {
            Name = defaultName,
            IsDefault = true,
            SortKey = SortKeyGenerator.Before(MinSortKey(all.Select(l => l.SortKey))),
        };
        await lists.UpsertAsync(list, ct).ConfigureAwait(false);
        return list;
    }

    /// <summary>リストを末尾に作る。</summary>
    public async Task<TaskList> CreateListAsync(string name, CancellationToken ct = default)
    {
        var all = await lists.GetAllAsync(ct).ConfigureAwait(false);
        var list = new TaskList
        {
            Name = RequireText(name, nameof(name)),
            SortKey = SortKeyGenerator.After(MaxSortKey(all.Select(l => l.SortKey))),
        };
        await lists.UpsertAsync(list, ct).ConfigureAwait(false);
        return list;
    }

    /// <summary>リストの名前を変える。</summary>
    public async Task<TaskList> RenameListAsync(Guid listId, string name, CancellationToken ct = default)
    {
        var list = await GetListOrThrowAsync(listId, ct).ConfigureAwait(false);
        list.Name = RequireText(name, nameof(name));
        await lists.UpsertAsync(list, ct).ConfigureAwait(false);
        return list;
    }

    /// <summary>リストを削除する（配下のタスクも削除する）。既定のリストは削除できない。</summary>
    public async Task DeleteListAsync(Guid listId, CancellationToken ct = default)
    {
        var list = await GetListOrThrowAsync(listId, ct).ConfigureAwait(false);
        if (list.IsDefault)
        {
            throw new InvalidOperationException("既定のリストは削除できません。");
        }

        foreach (var task in await items.GetByListAsync(listId, ct).ConfigureAwait(false))
        {
            await reminders.CancelAsync(task.Id).ConfigureAwait(false);
        }

        await lists.SoftDeleteAsync(listId, ct).ConfigureAwait(false);
    }

    /// <summary>リストを並べ替える。</summary>
    /// <param name="previousSortKey">移動先の直前のリストのキー。先頭なら null。</param>
    /// <param name="nextSortKey">移動先の直後のリストのキー。末尾なら null。</param>
    public async Task MoveListAsync(Guid listId, string? previousSortKey, string? nextSortKey, CancellationToken ct = default)
    {
        var list = await GetListOrThrowAsync(listId, ct).ConfigureAwait(false);
        list.SortKey = SortKeyGenerator.Between(previousSortKey, nextSortKey);
        await lists.UpsertAsync(list, ct).ConfigureAwait(false);
    }

    // ---- タスク ----

    /// <summary>タスクをリストの先頭に追加する。</summary>
    public async Task<TaskItem> AddTaskAsync(
        Guid listId,
        string title,
        bool addToMyDay = false,
        bool isImportant = false,
        DateOnly? dueDate = null,
        CancellationToken ct = default)
    {
        var item = new TaskItem
        {
            ListId = listId,
            Title = RequireText(title, nameof(title)),
            IsImportant = isImportant,
            DueDate = dueDate,
            MyDayDate = addToMyDay ? clock.Today : null,
            SortKey = await GetTopSortKeyAsync(listId, ct).ConfigureAwait(false),
        };
        await items.UpsertAsync(item, ct).ConfigureAwait(false);
        return item;
    }

    /// <summary>詳細ペインなどで書き換えたタスクを保存し、リマインダーを予約し直す。</summary>
    public async Task SaveTaskAsync(TaskItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.Title = RequireText(item.Title, nameof(item));
        await items.UpsertAsync(item, ct).ConfigureAwait(false);
        await UpdateReminderAsync(item).ConfigureAwait(false);
    }

    /// <summary>
    /// 完了／未完了を切り替える。
    /// 繰り返しのタスクを完了したときは、次の回のタスクを作って返す（元のタスクは完了のまま残す）。
    /// </summary>
    /// <returns>作った次の回のタスク。作らなかったときは null。</returns>
    public async Task<TaskItem?> SetCompletedAsync(Guid taskId, bool completed, CancellationToken ct = default)
    {
        var item = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
        if (item.IsCompleted == completed)
        {
            return null;
        }

        item.IsCompleted = completed;
        item.CompletedAt = completed ? clock.UtcNow : null;
        await items.UpsertAsync(item, ct).ConfigureAwait(false);
        await UpdateReminderAsync(item).ConfigureAwait(false);

        if (!completed || item.Recurrence is null)
        {
            return null;
        }

        var next = await CreateNextOccurrenceAsync(item, ct).ConfigureAwait(false);
        await UpdateReminderAsync(next).ConfigureAwait(false);
        return next;
    }

    /// <summary>重要フラグを切り替える。</summary>
    public Task SetImportantAsync(Guid taskId, bool important, CancellationToken ct = default) =>
        UpdateTaskAsync(taskId, t => t.IsImportant = important, ct);

    /// <summary>「今日の予定」に追加する／外す。</summary>
    public Task SetMyDayAsync(Guid taskId, bool inMyDay, CancellationToken ct = default) =>
        UpdateTaskAsync(taskId, t => t.MyDayDate = inMyDay ? clock.Today : null, ct);

    /// <summary>リスト内で並べ替える。</summary>
    /// <param name="previousSortKey">移動先の直前のタスクのキー。先頭なら null。</param>
    /// <param name="nextSortKey">移動先の直後のタスクのキー。末尾なら null。</param>
    public Task ReorderTaskAsync(Guid taskId, string? previousSortKey, string? nextSortKey, CancellationToken ct = default) =>
        UpdateTaskAsync(taskId, t => t.SortKey = SortKeyGenerator.Between(previousSortKey, nextSortKey), ct);

    /// <summary>別のリストの先頭へ移動する。</summary>
    public async Task MoveTaskToListAsync(Guid taskId, Guid targetListId, CancellationToken ct = default)
    {
        var item = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
        if (item.ListId == targetListId)
        {
            return;
        }

        _ = await GetListOrThrowAsync(targetListId, ct).ConfigureAwait(false);
        item.ListId = targetListId;
        item.SortKey = await GetTopSortKeyAsync(targetListId, ct).ConfigureAwait(false);
        await items.UpsertAsync(item, ct).ConfigureAwait(false);
    }

    /// <summary>タスクを削除する（論理削除）。</summary>
    public async Task DeleteTaskAsync(Guid taskId, CancellationToken ct = default)
    {
        await reminders.CancelAsync(taskId).ConfigureAwait(false);
        await items.SoftDeleteAsync(taskId, ct).ConfigureAwait(false);
    }

    // ---- ステップ ----

    /// <summary>ステップを末尾に追加する。</summary>
    public async Task<TaskStep> AddStepAsync(Guid taskId, string title, CancellationToken ct = default)
    {
        var existing = await steps.GetByTaskAsync(taskId, ct).ConfigureAwait(false);
        var step = new TaskStep
        {
            TaskId = taskId,
            Title = RequireText(title, nameof(title)),
            SortKey = SortKeyGenerator.After(MaxSortKey(existing.Select(s => s.SortKey))),
        };
        await steps.UpsertAsync(step, ct).ConfigureAwait(false);
        return step;
    }

    /// <summary>ステップの完了／未完了を切り替える。</summary>
    public async Task SetStepCompletedAsync(Guid stepId, bool completed, CancellationToken ct = default)
    {
        var step = await steps.GetAsync(stepId, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"ステップ {stepId} が見つかりません。");
        step.IsCompleted = completed;
        await steps.UpsertAsync(step, ct).ConfigureAwait(false);
    }

    /// <summary>ステップを削除する（論理削除）。</summary>
    public Task DeleteStepAsync(Guid stepId, CancellationToken ct = default) => steps.SoftDeleteAsync(stepId, ct);

    // ---- 内部 ----

    private async Task<TaskItem> CreateNextOccurrenceAsync(TaskItem completed, CancellationToken ct)
    {
        var baseDate = completed.DueDate ?? clock.Today;
        var nextDate = RecurrenceCalculator.GetNextDate(completed.Recurrence!, baseDate);
        var shift = TimeSpan.FromDays(nextDate.DayNumber - baseDate.DayNumber);

        var next = new TaskItem
        {
            ListId = completed.ListId,
            Title = completed.Title,
            Note = completed.Note,
            IsImportant = completed.IsImportant,
            DueDate = nextDate,
            ReminderAt = completed.ReminderAt + shift,
            Recurrence = completed.Recurrence,
            SortKey = await GetTopSortKeyAsync(completed.ListId, ct).ConfigureAwait(false),
        };
        await items.UpsertAsync(next, ct).ConfigureAwait(false);

        // ステップは未完了に戻して引き継ぐ
        foreach (var step in await steps.GetByTaskAsync(completed.Id, ct).ConfigureAwait(false))
        {
            await steps.UpsertAsync(
                new TaskStep { TaskId = next.Id, Title = step.Title, SortKey = step.SortKey },
                ct).ConfigureAwait(false);
        }

        return next;
    }

    private async Task UpdateTaskAsync(Guid taskId, Action<TaskItem> update, CancellationToken ct)
    {
        var item = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
        update(item);
        await items.UpsertAsync(item, ct).ConfigureAwait(false);
    }

    private Task UpdateReminderAsync(TaskItem item) =>
        !item.IsCompleted && !item.IsDeleted && item.ReminderAt > clock.UtcNow
            ? reminders.ScheduleAsync(item)
            : reminders.CancelAsync(item.Id);

    private async Task<string> GetTopSortKeyAsync(Guid listId, CancellationToken ct)
    {
        var existing = await items.GetByListAsync(listId, ct).ConfigureAwait(false);
        return SortKeyGenerator.Before(MinSortKey(existing.Select(t => t.SortKey)));
    }

    private async Task<TaskList> GetListOrThrowAsync(Guid listId, CancellationToken ct) =>
        await lists.GetAsync(listId, ct).ConfigureAwait(false)
        ?? throw new KeyNotFoundException($"リスト {listId} が見つかりません。");

    private async Task<TaskItem> GetTaskOrThrowAsync(Guid taskId, CancellationToken ct) =>
        await items.GetAsync(taskId, ct).ConfigureAwait(false)
        ?? throw new KeyNotFoundException($"タスク {taskId} が見つかりません。");

    private static string? MinSortKey(IEnumerable<string> keys) =>
        keys.Where(SortKeyGenerator.IsValid).Order(StringComparer.Ordinal).FirstOrDefault();

    private static string? MaxSortKey(IEnumerable<string> keys) =>
        keys.Where(SortKeyGenerator.IsValid).Order(StringComparer.Ordinal).LastOrDefault();

    private static string RequireText(string? text, string paramName)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed)
            ? throw new ArgumentException("空にはできません。", paramName)
            : trimmed;
    }
}
