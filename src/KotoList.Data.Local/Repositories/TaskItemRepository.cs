using KotoList.Core.Abstractions;
using KotoList.Core.Domain;
using KotoList.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Repositories;

/// <summary><see cref="ITaskItemRepository"/> の SQLite 実装。</summary>
public sealed class TaskItemRepository(IDbContextFactory<KotoListDbContext> factory, IClock clock) : ITaskItemRepository
{
    public async Task<IReadOnlyList<TaskItem>> GetByListAsync(Guid listId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Tasks.AsNoTracking()
            .Where(t => t.ListId == listId)
            .OrderBy(t => t.SortKey).ThenBy(t => t.CreatedAt).ThenBy(t => t.Id)
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TaskItem>> GetSmartListAsync(SmartListKind kind, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var query = db.Tasks.AsNoTracking().Where(SmartListRules.GetPredicate(kind, today));
        return await SmartListRules.ApplyOrder(query, kind).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TaskItem>> SearchAsync(string keyword, CancellationToken ct = default)
    {
        var k = keyword?.Trim();
        if (string.IsNullOrEmpty(k))
        {
            return [];
        }

        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Tasks.AsNoTracking()
            .Where(t => t.Title.Contains(k)
                || (t.Note != null && t.Note.Contains(k))
                || db.Steps.Any(s => s.TaskId == t.Id && s.Title.Contains(k)))
            .OrderBy(t => t.IsCompleted)
            .ThenBy(t => t.SortKey)
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<TaskItem?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TaskItem>> GetStayingInPlaceAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Tasks.AsNoTracking()
            .Where(t => t.StaysInPlace)
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task AddWithStepsAsync(TaskItem item, IReadOnlyList<TaskStep> steps, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(steps);
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);

        // SaveChanges は、まとめて 1 つのトランザクションで保存する
        db.Tasks.Add(item);
        db.Steps.AddRange(steps);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task UpsertAsync(TaskItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await db.UpsertAsync(db.Tasks, item, ct).ConfigureAwait(false);
    }

    public async Task SoftDeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var now = clock.UtcNow;

        await db.Steps.Where(s => s.TaskId == id).SoftDeleteAsync(now, ct).ConfigureAwait(false);
        await db.Tasks.Where(t => t.Id == id).SoftDeleteAsync(now, ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }
}
