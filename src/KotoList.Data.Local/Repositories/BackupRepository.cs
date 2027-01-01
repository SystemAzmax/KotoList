using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Repositories;

/// <summary><see cref="IBackupRepository"/> の SQLite 実装。</summary>
public sealed class BackupRepository(IDbContextFactory<KotoListDbContext> factory, IClock clock) : IBackupRepository
{
    public async Task<BackupSnapshot> ReadAllAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);

        // 3 つの表を同じ時点の内容で読む（間にほかのプロセスが変えると、リストの無いタスクなどが入るため）。
        // 読むだけなので、書き込みのロックを取らない deferred にする
        await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var tx = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(deferred: true);
        await db.Database.UseTransactionAsync(tx, ct).ConfigureAwait(false);

        var lists = await db.Lists.AsNoTracking().OrderBy(l => l.SortKey).ToListAsync(ct).ConfigureAwait(false);
        var tasks = await db.Tasks.AsNoTracking().OrderBy(t => t.ListId).ThenBy(t => t.SortKey).ToListAsync(ct).ConfigureAwait(false);
        var steps = await db.Steps.AsNoTracking().OrderBy(s => s.TaskId).ThenBy(s => s.SortKey).ToListAsync(ct).ConfigureAwait(false);
        return new BackupSnapshot(lists, tasks, steps);
    }

    public async Task ReplaceAllAsync(BackupSnapshot snapshot, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var now = clock.UtcNow;

        // 今のデータを論理削除する（同期のとき、削除も相手に伝えられるように）
        await db.Steps.SoftDeleteAsync(now, ct).ConfigureAwait(false);
        await db.Tasks.SoftDeleteAsync(now, ct).ConfigureAwait(false);
        await db.Lists.SoftDeleteAsync(now, ct).ConfigureAwait(false);

        // 同じ ID のレコード（論理削除したものを含む）があれば上書きして復活させ、無ければ追加する
        await AddOrUpdateAsync(db.Lists, snapshot.Lists, ct).ConfigureAwait(false);
        await AddOrUpdateAsync(db.Tasks, snapshot.Tasks, ct).ConfigureAwait(false);
        await AddOrUpdateAsync(db.Steps, snapshot.Steps, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    private static async Task AddOrUpdateAsync<T>(DbSet<T> set, IEnumerable<T> entities, CancellationToken ct)
        where T : SyncEntity
    {
        var existing = (await set.IgnoreQueryFilters().Select(x => x.Id).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        foreach (var entity in entities)
        {
            entity.IsDeleted = false;
            entity.DeletedAt = null;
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
