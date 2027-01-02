using System.Diagnostics;
using KotoList.Core.Abstractions;
using KotoList.Core.Domain;
using KotoList.Core.Models;

namespace KotoList.Core.Services;

/// <summary>
/// リストとタスクの操作（ドメインの操作をまとめたもの。設計書 6 章）。
/// ViewModel からはリポジトリを直接書き換えず、このサービスを呼ぶ。
/// </summary>
/// <remarks>
/// 変更する操作は、読み込んで書き換えて保存する。同時に走ると、後から保存した方が
/// 先の変更を古い値で上書きしてしまう（例: メモの保存と期限の設定）ので、変更する操作は 1 つずつ順に実行する。
/// 別のプロセス（MCP サーバー）とも重ならないよう、<see cref="IDataLock"/> を取ってから行う。
/// </remarks>
public sealed class TaskService(
    ITaskListRepository lists,
    ITaskItemRepository items,
    ITaskStepRepository steps,
    IReminderScheduler reminders,
    IClock clock,
    IDataLock? dataLock = null) : ILocalChangeGate
{
    /// <summary>通知の「後で再通知」で、次に知らせるまでの時間。</summary>
    public static readonly TimeSpan SnoozeDelay = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim gate = new(1, 1);

    private readonly Lock pendingLock = new();
    private int pendingChanges;
    private int finishedChanges;

    /// <summary>待つ時間の上限（<see cref="LimitWaiting"/>）。</summary>
    private readonly List<WaitingLimit> waitingLimits = [];

    /// <summary>進行中の変更が無くなると終わる。</summary>
    private TaskCompletionSource changesFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// リスト・タスク・ステップを変える操作が終わったとき（同期の「変えたとき」に使う。同期の形式 4 章）。
    /// 操作を行ったスレッドで呼ばれる。同期で受け取った変更の保存（<see cref="ILocalChangeGate"/>）では呼ばない。
    /// </summary>
    public event EventHandler? DataChanged;

    /// <summary>リスト・タスク・ステップを変える操作が、まだ終わっていないか（順番を待っているものも含む。同期の保存は含まない）。</summary>
    public bool HasPendingChanges
    {
        get
        {
            lock (pendingLock)
            {
                return pendingChanges > 0;
            }
        }
    }

    /// <summary>
    /// リスト・タスク・ステップを変える操作が終わるたびに増える番号（失敗したものも含み、同期の保存は含まない）。
    /// 読み込みの前と後で比べて、読んでいる間に変わったかを見分ける。
    /// </summary>
    public int ChangeVersion
    {
        get
        {
            lock (pendingLock)
            {
                return finishedChanges;
            }
        }
    }

    /// <summary>進行中の変更が、すべて終わるのを待つ（失敗しても例外にしない）。アプリを終わる前などに使う。</summary>
    public async Task WhenChangesFinishedAsync()
    {
        while (true)
        {
            Task finished;
            lock (pendingLock)
            {
                if (pendingChanges == 0)
                {
                    return;
                }

                finished = changesFinished.Task;
            }

            await finished.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// これから始める操作がほかのプロセスを待つ時間を、全部合わせて <paramref name="limit"/> までにする（アプリを終わる前に使う）。
    /// 過ぎたあとの操作は、待たずに 1 回だけ試す。返したものを破棄すると、元に戻る。
    /// </summary>
    public IDisposable LimitWaiting(TimeSpan limit)
    {
        var waiting = new WaitingLimit(this, limit);
        lock (pendingLock)
        {
            waitingLimits.Add(waiting);
        }

        return waiting;
    }

    // ---- リスト ----

    /// <summary>既定のリストを返す。無ければ作る。</summary>
    /// <param name="defaultName">作るときのリスト名（表示言語に合わせて UI 側で決める）。</param>
    public Task<TaskList> EnsureDefaultListAsync(string defaultName, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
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
            DataChanged?.Invoke(this, EventArgs.Empty);
            return list;
        }, ct, changesData: false);

    /// <summary>リストを末尾に作る。</summary>
    public Task<TaskList> CreateListAsync(string name, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            var all = await lists.GetAllAsync(ct).ConfigureAwait(false);
            var list = new TaskList
            {
                Name = RequireText(name, nameof(name)),
                SortKey = SortKeyGenerator.After(MaxSortKey(all.Select(l => l.SortKey))),
            };
            await lists.UpsertAsync(list, ct).ConfigureAwait(false);
            return list;
        }, ct);

    /// <summary>リストの名前を変える。</summary>
    public Task<TaskList> RenameListAsync(Guid listId, string name, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            var list = await GetListOrThrowAsync(listId, ct).ConfigureAwait(false);
            list.Name = RequireText(name, nameof(name));
            await lists.UpsertAsync(list, ct).ConfigureAwait(false);
            return list;
        }, ct);

    /// <summary>リストを削除する（配下のタスクも削除する）。既定のリストは削除できない。</summary>
    public Task DeleteListAsync(Guid listId, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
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
        }, ct);

    /// <summary>
    /// リストを並べ替える。ふつうは動かしたリストのキーだけを変える（前後のキーが同じときなどは、続くものも変える。
    /// <see cref="SortKeyGenerator.Reorder"/>）。
    /// </summary>
    /// <param name="movedListId">動かしたリスト。</param>
    /// <param name="orderedListIds">並べ替えたあとの順番に並べた、リストの ID。削除済みなど、見つからないものは無視する。</param>
    /// <returns>キーを変えたリスト。</returns>
    public Task<IReadOnlyList<TaskList>> ReorderListsAsync(Guid movedListId, IReadOnlyList<Guid> orderedListIds, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            ArgumentNullException.ThrowIfNull(orderedListIds);
            var all = await lists.GetAllAsync(ct).ConfigureAwait(false);
            var ordered = ArrangeAll(all, orderedListIds, movedListId);
            return await ReorderAsync(
                ordered,
                ordered.FindIndex(l => l.Id == movedListId),
                l => l.SortKey,
                (l, key) => l.SortKey = key,
                l => lists.UpsertAsync(l, ct)).ConfigureAwait(false);
        }, ct);

    // ---- タスク ----

    /// <summary>
    /// タスクをリストの末尾に追加する。順番を待つ間などにリストが削除されていたら、既定のリストに入れる
    /// （削除されたリストに入れると、どこにも出なくなるため）。
    /// </summary>
    /// <exception cref="KeyNotFoundException">リストも既定のリストも無い。</exception>
    public Task<TaskItem> AddTaskAsync(
        Guid listId,
        string title,
        bool addToMyDay = false,
        bool isImportant = false,
        DateOnly? dueDate = null,
        CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            title = RequireText(title, nameof(title));
            var all = await lists.GetAllAsync(ct).ConfigureAwait(false);
            if (all.All(l => l.Id != listId))
            {
                listId = all.FirstOrDefault(l => l.IsDefault)?.Id
                    ?? throw new KeyNotFoundException("既定のリストがありません。");
            }

            var item = new TaskItem
            {
                ListId = listId,
                Title = title,
                IsImportant = isImportant,
                DueDate = dueDate,
                MyDayDate = addToMyDay ? clock.Today : null,
                SortKey = await GetBottomSortKeyAsync(listId, ct).ConfigureAwait(false),
            };
            await items.UpsertAsync(item, ct).ConfigureAwait(false);
            return item;
        }, ct);

    /// <summary>
    /// すべての項目とステップを決めて、タスクをリストの末尾に作る。1 回で保存するので、途中で失敗しても中途半端なタスクは残らない。
    /// 繰り返しがあって期限が無いときは、今日を期限にする（<see cref="SetRecurrenceAsync"/> と同じ）。
    /// </summary>
    /// <exception cref="KeyNotFoundException">リストが無い。</exception>
    public Task<TaskItem> CreateTaskAsync(TaskDraft draft, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var title = RequireText(draft.Title, nameof(draft));
        var stepTitles = draft.Steps.Select(s => RequireText(s, nameof(draft))).ToList();
        return RunExclusiveAsync(async () =>
        {
            var list = draft.ListId is { } listId
                ? await GetListOrThrowAsync(listId, ct).ConfigureAwait(false)
                : (await lists.GetAllAsync(ct).ConfigureAwait(false)).FirstOrDefault(l => l.IsDefault)
                    ?? throw new KeyNotFoundException("既定のリストがありません。");
            var item = new TaskItem
            {
                ListId = list.Id,
                Title = title,
                Note = NormalizeNote(draft.Note),
                IsImportant = draft.IsImportant,
                DueDate = draft.DueDate,
                ReminderAt = draft.ReminderAt?.ToUniversalTime(),
                MyDayDate = draft.AddToMyDay ? clock.Today : null,
                SortKey = await GetBottomSortKeyAsync(list.Id, ct).ConfigureAwait(false),
            };
            ApplyRecurrence(item, draft.Recurrence);

            var newSteps = new List<TaskStep>();
            foreach (var stepTitle in stepTitles)
            {
                newSteps.Add(new TaskStep
                {
                    TaskId = item.Id,
                    Title = stepTitle,
                    SortKey = SortKeyGenerator.After(newSteps.LastOrDefault()?.SortKey),
                });
            }

            await items.AddWithStepsAsync(item, newSteps, ct).ConfigureAwait(false);
            await UpdateReminderAsync(item).ConfigureAwait(false);
            return item;
        }, ct);
    }

    /// <summary>
    /// タスクのいくつかの項目をまとめて変える。1 回で保存するので、一部の項目だけが変わることはない。
    /// 決まりは 1 つずつ変えるときと同じ（期限を消すと繰り返しも外れる、別のリストへは末尾に移すなど）。
    /// </summary>
    /// <exception cref="KeyNotFoundException">タスクか、移動先のリストが無い。</exception>
    public Task<TaskItem> EditTaskAsync(Guid taskId, TaskEdit edit, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var title = edit.Title is null ? null : RequireText(edit.Title, nameof(edit));
        return RunExclusiveAsync(async () =>
        {
            var item = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
            if (edit.ListId is { } listId && listId != item.ListId)
            {
                await MoveToListAsync(item, listId, ct).ConfigureAwait(false);
            }

            item.Title = title ?? item.Title;
            item.IsImportant = edit.IsImportant ?? item.IsImportant;
            if (edit.Note is not null || edit.Clear.HasFlag(TaskClearFields.Note))
            {
                item.Note = NormalizeNote(edit.Note);
            }

            if (edit.InMyDay is { } inMyDay)
            {
                item.MyDayDate = inMyDay ? clock.Today : null;
            }

            if (edit.DueDate is not null || edit.Clear.HasFlag(TaskClearFields.DueDate))
            {
                ApplyDueDate(item, edit.DueDate);
            }

            if (edit.Recurrence is not null || edit.Clear.HasFlag(TaskClearFields.Recurrence))
            {
                ApplyRecurrence(item, edit.Recurrence);
            }

            if (edit.ReminderAt is not null || edit.Clear.HasFlag(TaskClearFields.Reminder))
            {
                item.ReminderAt = edit.ReminderAt?.ToUniversalTime();
            }

            await items.UpsertAsync(item, ct).ConfigureAwait(false);
            await UpdateReminderAsync(item).ConfigureAwait(false);
            return item;
        }, ct);
    }

    /// <summary>書き換えたタスクをまとめて保存し、リマインダーを予約し直す。</summary>
    public Task SaveTaskAsync(TaskItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        return RunExclusiveAsync(async () =>
        {
            item.Title = RequireText(item.Title, nameof(item));
            await items.UpsertAsync(item, ct).ConfigureAwait(false);
            await UpdateReminderAsync(item).ConfigureAwait(false);
        }, ct);
    }

    /// <summary>
    /// 完了／未完了を切り替える。
    /// 繰り返しのタスクを完了したときは、次の回のタスクを作って返す（元のタスクは完了のまま残す）。
    /// 次の回の ID は完了したタスクの ID から決まるので、次の回がもうあれば作らない
    /// （完了を外してもう一度完了にしたときと、ほかの端末で作られて同期で届いたとき。同期の形式 3.6）。
    /// </summary>
    /// <returns>作った次の回のタスク。作らなかったときは null。</returns>
    public Task<TaskItem?> SetCompletedAsync(Guid taskId, bool completed, CancellationToken ct = default) =>
        SetCompletedAsync(taskId, completed, staysInPlace: false, ct);

    /// <summary>
    /// 完了／未完了を切り替える。<paramref name="staysInPlace"/> が true なら、完了にしたタスクを
    /// 完了済みに移さず、一覧のその場に残す（設計書 7.2。繰り返しのタスクは、次の回を作るので残さない）。
    /// </summary>
    /// <returns>作った次の回のタスク。作らなかったときは null。</returns>
    public Task<TaskItem?> SetCompletedAsync(Guid taskId, bool completed, bool staysInPlace, CancellationToken ct = default) =>
        SetCompletedAsync(taskId, completed, staysInPlace, movesStayingTask: false, ct);

    /// <summary>
    /// 完了にして、完了済みに移す。もう完了していて、その場に残しているタスクも移す（そのタスクだけの「完了したタスクを片付ける」）。
    /// </summary>
    /// <returns>作った次の回のタスク。作らなかったときは null。</returns>
    public Task<TaskItem?> CompleteAndMoveAsync(Guid taskId, CancellationToken ct = default) =>
        SetCompletedAsync(taskId, completed: true, staysInPlace: false, movesStayingTask: true, ct);

    private Task<TaskItem?> SetCompletedAsync(
        Guid taskId, bool completed, bool staysInPlace, bool movesStayingTask, CancellationToken ct) =>
        RunExclusiveAsync(async () =>
        {
            var item = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
            if (item.IsCompleted == completed)
            {
                if (movesStayingTask && item.StaysInPlace)
                {
                    item.StaysInPlace = false;
                    await items.UpsertAsync(item, ct).ConfigureAwait(false);
                }

                return null;
            }

            item.IsCompleted = completed;
            item.CompletedAt = completed ? clock.UtcNow : null;
            item.StaysInPlace = completed && staysInPlace && item.Recurrence is null;

            // 途中で終わっても次の回が欠けないよう、完了と次の回は一緒に保存する
            var next = completed && item.Recurrence is not null
                ? await CreateNextOccurrenceAsync(item, ct).ConfigureAwait(false)
                : null;
            if (next is null)
            {
                await items.UpsertAsync(item, ct).ConfigureAwait(false);
                await UpdateReminderAsync(item).ConfigureAwait(false);
                return null;
            }

            var nextSteps = (await steps.GetByTaskAsync(item.Id, ct).ConfigureAwait(false))
                .Select(s => new TaskStep { TaskId = next.Id, Title = s.Title, SortKey = s.SortKey }) // 未完了に戻して引き継ぐ
                .ToList();
            await items.SaveWithNextOccurrenceAsync(item, next, nextSteps, ct).ConfigureAwait(false);
            await UpdateReminderAsync(item).ConfigureAwait(false);
            await UpdateReminderAsync(next).ConfigureAwait(false);
            return next;
        }, ct);

    /// <summary>
    /// 「完了したタスクを片付ける」。その場に残しているタスクを、すべてのリストで完了済みに移す（設計書 7.2）。
    /// 同期で、ほかの端末でも完了済みに移る。
    /// </summary>
    public Task MoveStayingInPlaceTasksAsync(CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            foreach (var item in await items.GetStayingInPlaceAsync(ct).ConfigureAwait(false))
            {
                item.StaysInPlace = false;
                await items.UpsertAsync(item, ct).ConfigureAwait(false);
            }
        }, ct);

    /// <summary>タイトルを変える。通知にはタイトルを出すので、リマインダーも予約し直す。</summary>
    public Task<TaskItem> RenameTaskAsync(Guid taskId, string title, CancellationToken ct = default)
    {
        var trimmed = RequireText(title, nameof(title));
        return RunExclusiveAsync(async () =>
        {
            var item = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
            if (item.Title == trimmed)
            {
                return item;
            }

            item.Title = trimmed;
            await items.UpsertAsync(item, ct).ConfigureAwait(false);
            await UpdateReminderAsync(item).ConfigureAwait(false);
            return item;
        }, ct);
    }

    /// <summary>メモを変える。空白だけなら、メモなし（null）にする。</summary>
    public Task<TaskItem> SetNoteAsync(Guid taskId, string? note, CancellationToken ct = default) =>
        UpdateTaskAsync(taskId, t => t.Note = NormalizeNote(note), ct);

    /// <summary>重要フラグを切り替える。</summary>
    public Task<TaskItem> SetImportantAsync(Guid taskId, bool important, CancellationToken ct = default) =>
        UpdateTaskAsync(taskId, t => t.IsImportant = important, ct);

    /// <summary>「今日の予定」に追加する／外す。</summary>
    public Task<TaskItem> SetMyDayAsync(Guid taskId, bool inMyDay, CancellationToken ct = default) =>
        UpdateTaskAsync(taskId, t => t.MyDayDate = inMyDay ? clock.Today : null, ct);

    /// <summary>
    /// 期限を変える。期限を外すと、繰り返しも外す（繰り返しは期限を基準に次の回を決めるため）。
    /// </summary>
    public Task<TaskItem> SetDueDateAsync(Guid taskId, DateOnly? dueDate, CancellationToken ct = default) =>
        UpdateTaskAsync(taskId, t => ApplyDueDate(t, dueDate), ct);

    /// <summary>リマインダーの日時を変え、通知を予約し直す。null ならリマインダーを外す。</summary>
    public Task<TaskItem> SetReminderAsync(Guid taskId, DateTimeOffset? reminderAt, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            var item = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
            item.ReminderAt = reminderAt?.ToUniversalTime();
            await items.UpsertAsync(item, ct).ConfigureAwait(false);
            await UpdateReminderAsync(item).ConfigureAwait(false);
            return item;
        }, ct);

    /// <summary>リマインダーを <see cref="SnoozeDelay"/> 後に変える（通知の「後で再通知」）。</summary>
    public Task<TaskItem> SnoozeReminderAsync(Guid taskId, CancellationToken ct = default) =>
        SetReminderAsync(taskId, clock.UtcNow + SnoozeDelay, ct);

    /// <summary>
    /// これから知らせるリマインダーを、すべて予約し直す（起動時。通知の予約が消えていても元に戻るように）。
    /// </summary>
    public Task RescheduleRemindersAsync(CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            var now = clock.UtcNow;
            var pending = await items.GetSmartListAsync(SmartListKind.All, clock.Today, ct).ConfigureAwait(false);
            await reminders.RescheduleAllAsync(pending.Where(t => !t.IsCompleted && t.ReminderAt > now).ToList())
                .ConfigureAwait(false);
        }, ct, changesData: false);

    /// <summary>
    /// 繰り返しを変える。null なら繰り返しを外す。
    /// 期限が無いタスクに繰り返しを付けたときは、今日を期限にする（次の回の基準にするため）。
    /// </summary>
    public Task<TaskItem> SetRecurrenceAsync(Guid taskId, RecurrenceRule? rule, CancellationToken ct = default) =>
        UpdateTaskAsync(taskId, t => ApplyRecurrence(t, rule), ct);

    /// <summary>
    /// リストの中でタスクを並べ替える。ふつうは動かしたタスクのキーだけを変える（前後のキーが同じときなどは、続くものも変える。
    /// <see cref="SortKeyGenerator.Reorder"/>）。
    /// </summary>
    /// <param name="movedTaskId">動かしたタスク。</param>
    /// <param name="orderedTaskIds">
    /// 並べ替えたあとの順番に並べた、同じリストのタスクの ID（画面に並んでいる未完了のタスク）。
    /// 別のリストのものや削除済みなど、見つからないものは無視する。
    /// </param>
    /// <returns>キーを変えたタスク。</returns>
    public Task<IReadOnlyList<TaskItem>> ReorderTasksAsync(Guid movedTaskId, IReadOnlyList<Guid> orderedTaskIds, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            ArgumentNullException.ThrowIfNull(orderedTaskIds);
            var moved = await GetTaskOrThrowAsync(movedTaskId, ct).ConfigureAwait(false);
            var all = await items.GetByListAsync(moved.ListId, ct).ConfigureAwait(false);

            // 完了済みの側に出るものは、未完了のものと並ばないので加えない
            var shownIds = orderedTaskIds.ToHashSet();
            var ordered = ArrangeAll(
                all.Where(t => !t.IsCompleted || t.StaysInPlace || shownIds.Contains(t.Id)).ToList(), orderedTaskIds, movedTaskId);
            return await ReorderAsync(
                ordered,
                ordered.FindIndex(t => t.Id == movedTaskId),
                t => t.SortKey,
                (t, key) => t.SortKey = key,
                t => items.UpsertAsync(t, ct)).ConfigureAwait(false);
        }, ct);

    /// <summary>別のリストの末尾へ移動する。</summary>
    public Task MoveTaskToListAsync(Guid taskId, Guid targetListId, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            var item = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
            if (item.ListId == targetListId)
            {
                return;
            }

            await MoveToListAsync(item, targetListId, ct).ConfigureAwait(false);
            await items.UpsertAsync(item, ct).ConfigureAwait(false);
        }, ct);

    /// <summary>タスクを削除する（論理削除）。</summary>
    public Task DeleteTaskAsync(Guid taskId, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            await reminders.CancelAsync(taskId).ConfigureAwait(false);
            await items.SoftDeleteAsync(taskId, ct).ConfigureAwait(false);
        }, ct);

    /// <summary>複数のタスクをまとめて削除する（論理削除。完了済みのタスクの一括削除）。</summary>
    public Task DeleteTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            ArgumentNullException.ThrowIfNull(taskIds);
            foreach (var taskId in taskIds.Distinct())
            {
                await reminders.CancelAsync(taskId).ConfigureAwait(false);
                await items.SoftDeleteAsync(taskId, ct).ConfigureAwait(false);
            }
        }, ct);

    // ---- ステップ ----

    /// <summary>ステップを末尾に追加する。</summary>
    /// <exception cref="KeyNotFoundException">タスクが無い。</exception>
    public Task<TaskStep> AddStepAsync(Guid taskId, string title, CancellationToken ct = default) =>
        RunExclusiveAsync(async () =>
        {
            _ = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
            var existing = await steps.GetByTaskAsync(taskId, ct).ConfigureAwait(false);
            var step = new TaskStep
            {
                TaskId = taskId,
                Title = RequireText(title, nameof(title)),
                SortKey = SortKeyGenerator.After(MaxSortKey(existing.Select(s => s.SortKey))),
            };
            await steps.UpsertAsync(step, ct).ConfigureAwait(false);
            return step;
        }, ct);

    /// <summary>ステップのタイトルを変える。</summary>
    public Task<TaskStep> RenameStepAsync(Guid stepId, string title, CancellationToken ct = default)
    {
        var trimmed = RequireText(title, nameof(title));
        return UpdateStepAsync(stepId, s => s.Title = trimmed, ct);
    }

    /// <summary>ステップの完了／未完了を切り替える。</summary>
    public Task<TaskStep> SetStepCompletedAsync(Guid stepId, bool completed, CancellationToken ct = default) =>
        UpdateStepAsync(stepId, s => s.IsCompleted = completed, ct);

    /// <summary>ステップのタイトルと完了を、まとめて変える。null の項目は変えない。</summary>
    /// <exception cref="KeyNotFoundException">ステップが無い。</exception>
    public Task<TaskStep> EditStepAsync(Guid stepId, string? title, bool? completed, CancellationToken ct = default)
    {
        var trimmed = title is null ? null : RequireText(title, nameof(title));
        return UpdateStepAsync(stepId, s =>
        {
            s.Title = trimmed ?? s.Title;
            s.IsCompleted = completed ?? s.IsCompleted;
        }, ct);
    }

    /// <summary>ステップを削除する（論理削除）。</summary>
    public Task DeleteStepAsync(Guid stepId, CancellationToken ct = default) =>
        RunExclusiveAsync(() => steps.SoftDeleteAsync(stepId, ct), ct);

    // ---- 内部 ----

    /// <summary>同期で受け取った変更を保存するときに使う。<see cref="DataChanged"/> は呼ばない。</summary>
    Task<T> ILocalChangeGate.RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken ct) =>
        RunExclusiveAsync(action, ct, changesData: false);

    /// <summary>ほかの操作が終わるのを待ってから行う。</summary>
    /// <param name="changesData">データを変える操作か（終わったら <see cref="DataChanged"/> を呼ぶ）。</param>
    private async Task<T> RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken ct, bool changesData = true)
    {
        if (!changesData)
        {
            return await RunInGateAsync(action, ct).ConfigureAwait(false);
        }

        lock (pendingLock)
        {
            if (pendingChanges++ == 0)
            {
                changesFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        try
        {
            var result = await RunInGateAsync(action, ct).ConfigureAwait(false);
            DataChanged?.Invoke(this, EventArgs.Empty);
            return result;
        }
        finally
        {
            lock (pendingLock)
            {
                finishedChanges++;
                if (--pendingChanges == 0)
                {
                    changesFinished.SetResult();
                }
            }
        }
    }

    /// <summary>今からロックを待ってよい時間。上限を決めていなければ null。</summary>
    private TimeSpan? GetMaxWait()
    {
        lock (pendingLock)
        {
            return waitingLimits.Count == 0 ? null : waitingLimits.Min(l => l.Remaining);
        }
    }

    private async Task<T> RunInGateAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var acquired = dataLock is null ? null : await dataLock.AcquireAsync(ct, GetMaxWait()).ConfigureAwait(false);
            return await action().ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private Task RunExclusiveAsync(Func<Task> action, CancellationToken ct, bool changesData = true) =>
        RunExclusiveAsync(
            async () =>
            {
                await action().ConfigureAwait(false);
                return true;
            },
            ct,
            changesData);

    /// <summary>
    /// 繰り返しの次の回を作る（保存はしない）。同じ ID の次の回がもうあるときと、次の回の日付が扱える範囲を越えるときは null を返す。
    /// 削除してあれば、作り直して戻す（同じ ID のレコードを上書きする）。
    /// </summary>
    private async Task<TaskItem?> CreateNextOccurrenceAsync(TaskItem completed, CancellationToken ct)
    {
        var nextId = DeterministicId.ForNextOccurrence(completed.Id);
        if (await items.GetAsync(nextId, ct).ConfigureAwait(false) is not null)
        {
            return null;
        }

        var baseDate = completed.DueDate ?? clock.Today;
        if (RecurrenceCalculator.TryGetNextDate(completed.Recurrence!, baseDate) is not { } nextDate)
        {
            return null;
        }

        // 日数を UTC の時刻に足すので、夏時間のある地域では、切り替わりをまたぐと 1 時間ずれる（設計書 7.2 の「知っている制限」）
        var shift = TimeSpan.FromDays(nextDate.DayNumber - baseDate.DayNumber);
        if (completed.ReminderAt is { } reminderAt && DateTimeOffset.MaxValue - reminderAt < shift)
        {
            return null;
        }

        return new TaskItem
        {
            Id = nextId,
            ListId = completed.ListId,
            Title = completed.Title,
            Note = completed.Note,
            IsImportant = completed.IsImportant,
            DueDate = nextDate,
            ReminderAt = completed.ReminderAt + shift,
            Recurrence = completed.Recurrence,
            SortKey = await GetSortKeyAfterAsync(completed, ct).ConfigureAwait(false),
        };
    }

    private static string? NormalizeNote(string? note) => InputText.Note(note) is { Length: > 0 } text ? text : null;

    /// <summary>期限を変える。期限を外すと、繰り返しも外す。</summary>
    private static void ApplyDueDate(TaskItem item, DateOnly? dueDate)
    {
        item.DueDate = dueDate;
        if (dueDate is null)
        {
            item.Recurrence = null;
        }
    }

    /// <summary>繰り返しを変える。期限が無いタスクに付けたときは、今日を期限にする。</summary>
    private void ApplyRecurrence(TaskItem item, RecurrenceRule? rule)
    {
        item.Recurrence = rule is null ? null : rule with { Interval = Math.Max(1, rule.Interval) };
        if (rule is not null)
        {
            item.DueDate ??= clock.Today;
        }
    }

    /// <summary>別のリストの末尾に入れる（保存はしない）。</summary>
    private async Task MoveToListAsync(TaskItem item, Guid targetListId, CancellationToken ct)
    {
        _ = await GetListOrThrowAsync(targetListId, ct).ConfigureAwait(false);
        item.ListId = targetListId;
        item.SortKey = await GetBottomSortKeyAsync(targetListId, ct).ConfigureAwait(false);
    }

    private Task<TaskItem> UpdateTaskAsync(Guid taskId, Action<TaskItem> update, CancellationToken ct) =>
        RunExclusiveAsync(async () =>
        {
            var item = await GetTaskOrThrowAsync(taskId, ct).ConfigureAwait(false);
            update(item);
            await items.UpsertAsync(item, ct).ConfigureAwait(false);
            return item;
        }, ct);

    private Task<TaskStep> UpdateStepAsync(Guid stepId, Action<TaskStep> update, CancellationToken ct) =>
        RunExclusiveAsync(async () =>
        {
            var step = await steps.GetAsync(stepId, ct).ConfigureAwait(false)
                ?? throw new KeyNotFoundException($"ステップ {stepId} が見つかりません。");
            update(step);
            await steps.UpsertAsync(step, ct).ConfigureAwait(false);
            return step;
        }, ct);

    private Task UpdateReminderAsync(TaskItem item) =>
        !item.IsCompleted && !item.IsDeleted && item.ReminderAt > clock.UtcNow
            ? reminders.ScheduleAsync(item)
            : reminders.CancelAsync(item.Id);

    /// <summary>
    /// 画面で並べ替えた順に、画面にまだ出ていないもの（追加したばかりのものや、ほかのプロセスが足したもの）を加える。
    /// 加えないと、動かしたもののキーが、それらのキーと重なることがある。加える位置は、今の並びで次にあるものの前（無ければ末尾）。
    /// </summary>
    /// <param name="all">今の並び。</param>
    /// <param name="orderedIds">画面で並べ替えた順。</param>
    /// <param name="movedId">動かしたもの（今の並びでの位置は、もう使わない）。</param>
    private static List<T> ArrangeAll<T>(IReadOnlyList<T> all, IReadOnlyList<Guid> orderedIds, Guid movedId)
        where T : SyncEntity
    {
        var byId = all.ToDictionary(e => e.Id);
        var ordered = orderedIds.Select(id => byId.GetValueOrDefault(id)).OfType<T>().ToList();
        var shown = ordered.Select(e => e.Id).ToHashSet();

        // 後ろから見ると、次にあるものは、いつも先に入っている
        T? next = null;
        foreach (var entity in all.Reverse().Where(e => e.Id != movedId))
        {
            if (!shown.Contains(entity.Id))
            {
                ordered.Insert(next is null ? ordered.Count : ordered.IndexOf(next), entity);
            }

            next = entity;
        }

        return ordered;
    }

    /// <summary>並べ替えたあとのキーを決めて、キーが変わったものだけを保存する。</summary>
    private static async Task<IReadOnlyList<T>> ReorderAsync<T>(
        IReadOnlyList<T> ordered,
        int movedIndex,
        Func<T, string?> getKey,
        Action<T, string> setKey,
        Func<T, Task> save)
    {
        if (movedIndex < 0)
        {
            throw new KeyNotFoundException("動かした項目が、並べた項目の中にありません。");
        }

        var keys = SortKeyGenerator.Reorder(ordered.Select(getKey).ToList(), movedIndex);
        var changed = new List<T>();
        for (var i = 0; i < ordered.Count; i++)
        {
            if (keys[i] != getKey(ordered[i]))
            {
                setKey(ordered[i], keys[i]);
                await save(ordered[i]).ConfigureAwait(false);
                changed.Add(ordered[i]);
            }
        }

        return changed;
    }

    /// <summary>リストの末尾に入るキー（タスクの追加と、別のリストへの移動。入力欄が一覧の下にあるため）。</summary>
    private async Task<string> GetBottomSortKeyAsync(Guid listId, CancellationToken ct)
    {
        var existing = await items.GetByListAsync(listId, ct).ConfigureAwait(false);
        return SortKeyGenerator.After(MaxSortKey(existing.Select(t => t.SortKey)));
    }

    /// <summary>
    /// 完了したタスクのすぐ後ろに入るキー（繰り返しの次の回を、完了したタスクがあった場所に入れるため）。
    /// 完了したタスクのキーが正しくないときは、リストの末尾にする。
    /// </summary>
    private async Task<string> GetSortKeyAfterAsync(TaskItem completed, CancellationToken ct)
    {
        if (!SortKeyGenerator.IsValid(completed.SortKey))
        {
            return await GetBottomSortKeyAsync(completed.ListId, ct).ConfigureAwait(false);
        }

        var existing = await items.GetByListAsync(completed.ListId, ct).ConfigureAwait(false);
        var following = MinSortKey(existing
            .Select(t => t.SortKey)
            .Where(k => string.CompareOrdinal(k, completed.SortKey) > 0));
        return SortKeyGenerator.Between(completed.SortKey, following);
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
        var line = InputText.SingleLine(text);
        return line.Length == 0 ? throw new ArgumentException("空にはできません。", paramName) : line;
    }

    private sealed class WaitingLimit(TaskService owner, TimeSpan limit) : IDisposable
    {
        private readonly long started = Stopwatch.GetTimestamp();

        public TimeSpan Remaining
        {
            get
            {
                var remaining = limit - Stopwatch.GetElapsedTime(started);
                return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
            }
        }

        public void Dispose()
        {
            lock (owner.pendingLock)
            {
                owner.waitingLimits.Remove(this);
            }
        }
    }
}
