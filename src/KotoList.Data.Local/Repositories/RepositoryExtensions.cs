using KotoList.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Repositories;

internal static class RepositoryExtensions
{
    /// <summary>
    /// 無ければ追加し、あれば全項目を更新する。
    /// 論理削除済みのレコードと同じ ID なら、それを更新する（同期や取り込みで復活させるとき）。
    /// </summary>
    public static async Task UpsertAsync<T>(this KotoListDbContext db, DbSet<T> set, T entity, CancellationToken ct)
        where T : SyncEntity
    {
        var exists = await set.IgnoreQueryFilters().AnyAsync(x => x.Id == entity.Id, ct).ConfigureAwait(false);
        if (exists)
        {
            set.Update(entity);
        }
        else
        {
            set.Add(entity);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// まとめて論理削除する。ExecuteUpdate は SaveChanges を通らないので、UpdatedAt もここで設定する。
    /// </summary>
    public static Task<int> SoftDeleteAsync<T>(this IQueryable<T> query, DateTimeOffset now, CancellationToken ct)
        where T : SyncEntity =>
        query.ExecuteUpdateAsync(
            s => s.SetProperty(x => x.IsDeleted, true)
                  .SetProperty(x => x.DeletedAt, now)
                  .SetProperty(x => x.UpdatedAt, now),
            ct);
}
