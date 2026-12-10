using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Repositories;

/// <summary><see cref="ITaskListRepository"/> の SQLite 実装。</summary>
public sealed class TaskListRepository(IDbContextFactory<KotoListDbContext> factory, IClock clock) : ITaskListRepository
{
    public async Task<IReadOnlyList<TaskList>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Lists.AsNoTracking().OrderBy(x => x.SortKey).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<TaskList?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Lists.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
    }

    public async Task UpsertAsync(TaskList list, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(list);
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await db.UpsertAsync(db.Lists, list, ct).ConfigureAwait(false);
    }

    public async Task SoftDeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var now = clock.UtcNow;

        var taskIds = db.Tasks.Where(t => t.ListId == id).Select(t => t.Id);
        await db.Steps.Where(s => taskIds.Contains(s.TaskId)).SoftDeleteAsync(now, ct).ConfigureAwait(false);
        await db.Tasks.Where(t => t.ListId == id).SoftDeleteAsync(now, ct).ConfigureAwait(false);
        await db.Lists.Where(l => l.Id == id).SoftDeleteAsync(now, ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }
}
