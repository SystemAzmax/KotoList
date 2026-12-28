using KotoList.Core.Abstractions;
using KotoList.Core.Import;
using KotoList.Data.Local.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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
    /// <param name="readOnly">
    /// 読むだけにするか（MCP サーバー）。書き込みは失敗し、ファイルが無いときも作らない。
    /// </param>
    public static IServiceCollection AddKotoListLocalData(
        this IServiceCollection services, string databasePath, bool readOnly = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(databasePath);

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
        }.ToString();

        services.AddDbContextFactory<KotoListDbContext>(o => o.UseSqlite(connectionString));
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
public sealed class LocalDatabaseInitializer(IDbContextFactory<KotoListDbContext> factory)
{
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await db.Database.MigrateAsync(ct).ConfigureAwait(false);
    }
}
