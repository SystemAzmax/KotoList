using KotoList.Core.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local;

/// <summary><see cref="ILocalDatabaseReadiness"/> の SQLite 実装。</summary>
internal sealed class LocalDatabaseReadiness(IDbContextFactory<KotoListDbContext> factory, string databasePath)
    : ILocalDatabaseReadiness
{
    public async Task<bool> IsReadyAsync(CancellationToken ct = default)
    {
        // ファイルが無いときに開くと、書き込める接続では空のデータベースができてしまう
        if (!File.Exists(databasePath))
        {
            return false;
        }

        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var applied = await db.Database.GetAppliedMigrationsAsync(ct).ConfigureAwait(false);

        // 古いとき（アプリの更新後にまだ起動していない）も、新しいとき（先に新しい版が使った）も、使わない
        return applied.SequenceEqual(db.Database.GetMigrations());
    }
}
