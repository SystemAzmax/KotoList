using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Repositories;

/// <summary><see cref="ISyncRepository"/> の SQLite 実装。</summary>
public sealed class SyncRepository(IDbContextFactory<KotoListDbContext> factory) : ISyncRepository
{
    public async Task<SyncSnapshot> ReadAllAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var lists = await db.Lists.IgnoreQueryFilters().AsNoTracking()
            .ToListAsync(ct).ConfigureAwait(false);
        var tasks = await db.Tasks.IgnoreQueryFilters().AsNoTracking()
            .ToListAsync(ct).ConfigureAwait(false);

        // 論理削除していないタスクの、論理削除していないステップ
        var steps = await db.Steps.IgnoreQueryFilters().AsNoTracking()
            .Where(s => !s.IsDeleted)
            .Join(db.Tasks.IgnoreQueryFilters().Where(t => !t.IsDeleted), s => s.TaskId, t => t.Id, (s, _) => s)
            .ToListAsync(ct).ConfigureAwait(false);
        var stepsByTask = steps.ToLookup(s => s.TaskId);

        return new SyncSnapshot(
            lists,
            tasks.Select(t => new SyncTaskRecord(t, stepsByTask[t.Id].ToList())).ToList());
    }

    public async Task ApplyAsync(IReadOnlyList<TaskList> lists, IReadOnlyList<SyncTaskRecord> tasks, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lists);
        ArgumentNullException.ThrowIfNull(tasks);
        if (lists.Count == 0 && tasks.Count == 0)
        {
            return;
        }

        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        db.PreserveSyncStamps = true;
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        await AddOrUpdateAsync(db.Lists, lists, ct).ConfigureAwait(false);
        await AddOrUpdateAsync(db.Tasks, tasks.Select(r => r.Task).ToList(), ct).ConfigureAwait(false);
        await ReplaceStepsAsync(db, tasks, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    public async Task PurgeAsync(IReadOnlyCollection<Guid> listIds, IReadOnlyCollection<Guid> taskIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(listIds);
        ArgumentNullException.ThrowIfNull(taskIds);
        if (listIds.Count == 0 && taskIds.Count == 0)
        {
            return;
        }

        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var taskIdList = taskIds.ToList();
        var purgedTasks = db.Tasks.IgnoreQueryFilters().Where(t => t.IsDeleted && taskIdList.Contains(t.Id));
        await db.Steps.IgnoreQueryFilters()
            .Where(s => purgedTasks.Select(t => t.Id).Contains(s.TaskId))
            .ExecuteDeleteAsync(ct).ConfigureAwait(false);
        await purgedTasks.ExecuteDeleteAsync(ct).ConfigureAwait(false);

        // まだタスク（削除の記録を含む）が属しているリストは消さない（消すと、外部キーでタスクまで消えるため）
        var listIdList = listIds.ToList();
        await db.Lists.IgnoreQueryFilters()
            .Where(l => l.IsDeleted
                && listIdList.Contains(l.Id)
                && !db.Tasks.IgnoreQueryFilters().Any(t => t.ListId == l.Id))
            .ExecuteDeleteAsync(ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    private static async Task AddOrUpdateAsync<T>(DbSet<T> set, IReadOnlyList<T> entities, CancellationToken ct)
        where T : SyncEntity
    {
        if (entities.Count == 0)
        {
            return;
        }

        var ids = entities.Select(e => e.Id).ToList();
        var existing = (await set.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).Select(x => x.Id)
            .ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        foreach (var entity in entities)
        {
            if (existing.Contains(entity.Id))
            {
                set.Update(entity);
            }
            else
            {
                set.Add(entity);
            }
        }
    }

    /// <summary>
    /// タスクのステップを、受け取ったステップに置き換える。ステップは 1 件ずつ同期しないので、
    /// 無くなったステップは論理削除せずに消す。
    /// </summary>
    private static async Task ReplaceStepsAsync(KotoListDbContext db, IReadOnlyList<SyncTaskRecord> tasks, CancellationToken ct)
    {
        if (tasks.Count == 0)
        {
            return;
        }

        var taskIds = tasks.Select(r => r.Task.Id).ToList();
        var existing = await db.Steps.IgnoreQueryFilters()
            .Where(s => taskIds.Contains(s.TaskId))
            .ToListAsync(ct).ConfigureAwait(false);
        var existingById = existing.ToDictionary(s => s.Id);

        // ほかのタスクのステップと ID がぶつかったもの（ふつうは起きない）。足すと主キーの重複で、同期がずっと失敗する
        var receivedIds = tasks.Where(r => !r.Task.IsDeleted).SelectMany(r => r.Steps).Select(s => s.Id).Distinct().ToList();
        var usedByOthers = (await db.Steps.IgnoreQueryFilters()
            .Where(s => receivedIds.Contains(s.Id) && !taskIds.Contains(s.TaskId))
            .Select(s => s.Id)
            .ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var kept = new HashSet<Guid>();

        foreach (var record in tasks)
        {
            var steps = record.Task.IsDeleted ? [] : record.Steps;
            foreach (var step in steps)
            {
                if (usedByOthers.Contains(step.Id) || !kept.Add(step.Id))
                {
                    continue; // 同じ ID が 2 つあれば先のもの（同期の形式 2.8）
                }

                if (existingById.TryGetValue(step.Id, out var current))
                {
                    if (current.TaskId != record.Task.Id)
                    {
                        // 別のタスクのステップと ID がぶつかった（ふつうは起きない）。そのステップは取り込まない
                        continue;
                    }

                    current.Title = step.Title;
                    current.IsCompleted = step.IsCompleted;
                    current.SortKey = step.SortKey;
                    current.CreatedAt = step.CreatedAt;
                    current.UpdatedAt = record.Task.UpdatedAt;
                    current.UpdatedBy = null;
                    current.IsDeleted = false;
                    current.DeletedAt = null;
                }
                else
                {
                    db.Steps.Add(new TaskStep
                    {
                        Id = step.Id,
                        TaskId = record.Task.Id,
                        Title = step.Title,
                        IsCompleted = step.IsCompleted,
                        SortKey = step.SortKey,
                        CreatedAt = step.CreatedAt,
                        UpdatedAt = record.Task.UpdatedAt,
                    });
                }
            }
        }

        db.Steps.RemoveRange(existing.Where(s => !kept.Contains(s.Id)));
    }
}
