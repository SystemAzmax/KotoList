using KotoList.Core.Abstractions;
using KotoList.Core.Import;
using KotoList.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Repositories;

/// <summary><see cref="IImportRepository"/> の SQLite 実装。</summary>
public sealed class ImportRepository(IDbContextFactory<KotoListDbContext> factory, IClock clock) : IImportRepository
{
    public async Task<IReadOnlyList<TaskList>> GetListsBySourceAsync(string source, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Lists.AsNoTracking().Where(l => l.Source == source).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TaskItem>> GetTasksBySourceAsync(string source, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Tasks.AsNoTracking().Where(t => t.Source == source).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task SaveAsync(ImportBatch batch, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        if (batch.ReplaceStepsOfTaskIds.Count > 0)
        {
            var taskIds = batch.ReplaceStepsOfTaskIds.ToList();
            await db.Steps.Where(s => taskIds.Contains(s.TaskId)).SoftDeleteAsync(clock.UtcNow, ct).ConfigureAwait(false);
        }

        await AddOrUpdateAsync(db.Lists, batch.Lists, ct).ConfigureAwait(false);
        await AddOrUpdateAsync(db.Tasks, batch.Tasks, ct).ConfigureAwait(false);
        db.Steps.AddRange(batch.Steps);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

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
}
