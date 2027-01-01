using KotoList.Core.Abstractions;
using KotoList.Core.Domain;
using KotoList.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Repositories;

/// <summary><see cref="ITaskItemRepository"/> の SQLite 実装。</summary>
public sealed class TaskItemRepository(IDbContextFactory<KotoListDbContext> factory, IClock clock) : ITaskItemRepository
{
    /// <summary>検索できる長さの上限。SQLite の LIKE は、50,000 バイトを超えるパターンでエラーになる（1 文字は最大 3 バイト、エスケープで最大 2 倍）。</summary>
    private const int MaximumKeywordLength = 5000;

    private const string LikeEscape = "\\";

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
        if (string.IsNullOrEmpty(k) || k.Length > MaximumKeywordLength)
        {
            return [];
        }

        // Contains は大文字と小文字を区別するので、LIKE を使う（区別しないのは半角の英字だけ。SQLite の仕様）
        var pattern = $"%{EscapeLike(k)}%";
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Tasks.AsNoTracking()
            .Where(t => EF.Functions.Like(t.Title, pattern, LikeEscape)
                || (t.Note != null && EF.Functions.Like(t.Note, pattern, LikeEscape))
                || db.Steps.Any(s => s.TaskId == t.Id && EF.Functions.Like(s.Title, pattern, LikeEscape)))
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

    public async Task SaveWithNextOccurrenceAsync(
        TaskItem completed, TaskItem next, IReadOnlyList<TaskStep> nextSteps, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(completed);
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(nextSteps);
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        await db.UpsertAsync(db.Tasks, completed, ct).ConfigureAwait(false);
        await db.UpsertAsync(db.Tasks, next, ct).ConfigureAwait(false);
        db.Steps.AddRange(nextSteps);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);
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

    private static string EscapeLike(string text) => text
        .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
        .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
        .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
}
