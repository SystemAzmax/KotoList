using KotoList.Core.Abstractions;
using KotoList.Core.Import;
using KotoList.Data.Local.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace KotoList.Data.Local;

/// <summary>ローカル保存の DI 登録。</summary>
public static class LocalDataServiceCollectionExtensions
{
    /// <summary>
    /// SQLite のリポジトリを登録する。<see cref="IClock"/> は別に登録しておくこと。
    /// </summary>
    /// <param name="services">サービスの登録先。</param>
    /// <param name="databasePath">SQLite のファイルのパス。</param>
    /// <param name="createIfMissing">
    /// ファイルが無いときに作るか。MCP サーバーは false にする（データベースはアプリが起動時に作る）。
    /// </param>
    public static IServiceCollection AddKotoListLocalData(
        this IServiceCollection services, string databasePath, bool createIfMissing = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(databasePath);

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = createIfMissing ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite,
        }.ToString();

        services.AddDbContextFactory<KotoListDbContext>(o => o.UseSqlite(connectionString));
        services.AddSingleton<IDataLock>(new FileDataLock(databasePath + ".lock", FileDataLock.DefaultTimeout));
        services.AddSingleton<ITaskListRepository, TaskListRepository>();
        services.AddSingleton<ITaskItemRepository, TaskItemRepository>();
        services.AddSingleton<ITaskStepRepository, TaskStepRepository>();
        services.AddSingleton<IBackupRepository, BackupRepository>();
        services.AddSingleton<IImportRepository, ImportRepository>();
        services.AddSingleton<ISyncRepository, SyncRepository>();
        services.AddSingleton<LocalDatabaseInitializer>();
        services.AddSingleton<ILocalDatabaseReadiness>(sp => new LocalDatabaseReadiness(
            sp.GetRequiredService<IDbContextFactory<KotoListDbContext>>(), databasePath));
        return services;
    }
}

/// <summary>起動時にデータベースを最新のスキーマにする（設計書 11 章：マイグレーションを起動時に自動適用）。</summary>
/// <remarks>
/// EF Core は、適用するものが無くても <c>__EFMigrationsLock</c> に行を入れ、終わると消す。その間にプロセスが終わると行が残り、
/// 次の <c>MigrateAsync</c> が待ち続ける。そのため、適用するものがあるときだけ呼び、その前に残った行を消す
/// （データのロックの中で行うので、ほかのプロセスが適用している途中の行を消すことはない）。
/// </remarks>
public sealed class LocalDatabaseInitializer(IDbContextFactory<KotoListDbContext> factory, IDataLock dataLock)
{
    /// <summary>マイグレーションを待つ時間の上限。</summary>
    private static readonly TimeSpan MigrationTimeout = TimeSpan.FromMinutes(1);

    /// <exception cref="DataLockTimeoutException">ほかのプロセスが、データを変え続けている。</exception>
    /// <exception cref="TimeoutException">マイグレーションが終わらなかった。</exception>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        if (!(await db.Database.GetPendingMigrationsAsync(ct).ConfigureAwait(false)).Any())
        {
            return;
        }

        using var acquired = await dataLock.AcquireAsync(ct).ConfigureAwait(false);
        await DeleteStaleMigrationLockAsync(db, ct).ConfigureAwait(false);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(MigrationTimeout);
        try
        {
            await db.Database.MigrateAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("マイグレーションが終わりませんでした。", ex);
        }
    }

    private static async Task DeleteStaleMigrationLockAsync(KotoListDbContext db, CancellationToken ct)
    {
        // ファイルが無いときに開くと、空のファイルができて、MigrateAsync が WAL にする所を通らない
        if (!await db.GetService<IRelationalDatabaseCreator>().ExistsAsync(ct).ConfigureAwait(false))
        {
            return;
        }

        var tables = await db.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsLock'")
            .SingleAsync(ct).ConfigureAwait(false);
        if (tables > 0)
        {
            await db.Database.ExecuteSqlAsync($"DELETE FROM __EFMigrationsLock", ct).ConfigureAwait(false);
        }
    }
}
