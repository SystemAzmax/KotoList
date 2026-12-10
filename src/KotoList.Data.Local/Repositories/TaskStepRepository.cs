using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Repositories;

/// <summary><see cref="ITaskStepRepository"/> の SQLite 実装。</summary>
public sealed class TaskStepRepository(IDbContextFactory<KotoListDbContext> factory, IClock clock) : ITaskStepRepository
{
    public async Task<IReadOnlyList<TaskStep>> GetByTaskAsync(Guid taskId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Steps.AsNoTracking()
            .Where(s => s.TaskId == taskId)
            .OrderBy(s => s.SortKey)
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<TaskStep?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Steps.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct).ConfigureAwait(false);
    }

    public async Task UpsertAsync(TaskStep step, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(step);
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await db.UpsertAsync(db.Steps, step, ct).ConfigureAwait(false);
    }

    public async Task SoftDeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await db.Steps.Where(s => s.Id == id).SoftDeleteAsync(clock.UtcNow, ct).ConfigureAwait(false);
    }
}
