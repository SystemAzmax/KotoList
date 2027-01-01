using System.Data.Common;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Data.Local.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace KotoList.Data.Local.Tests;

/// <summary>データベースのファイル（一時フォルダー）を使い、起動したときの準備と、ほかのプロセスが変えている間の読み込みを確かめる。</summary>
public sealed class DatabaseFileTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("kotolist-db-").FullName;
    private readonly TestClock clock = new();

    private string DatabasePath => Path.Combine(directory, "kotolist.db");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task Initialize_ファイルが無ければ_WALのデータベースを作る()
    {
        await using var services = CreateServices();

        await services.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct);

        await using var db = await OpenAsync(services);
        (await db.Database.GetPendingMigrationsAsync(Ct)).ShouldBeEmpty();
        (await db.Database.SqlQuery<string>($"SELECT journal_mode AS Value FROM pragma_journal_mode").SingleAsync(Ct)).ShouldBe("wal");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Initialize_マイグレーションのロックの行が残っていても終わる(bool hasPending)
    {
        await using var services = CreateServices();
        var initializer = services.GetRequiredService<LocalDatabaseInitializer>();
        await initializer.InitializeAsync(Ct);
        await using var db = await OpenAsync(services);
        if (hasPending)
        {
            await db.Database.MigrateAsync(db.Database.GetMigrations().SkipLast(1).Last(), Ct);
        }

        await db.Database.ExecuteSqlAsync($"INSERT INTO __EFMigrationsLock (Id, Timestamp) VALUES (1, '2026-01-01 00:00:00')", Ct);

        await initializer.InitializeAsync(Ct).WaitAsync(TimeSpan.FromSeconds(20), Ct);

        (await db.Database.GetPendingMigrationsAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task バックアップ用の読み込み_途中でほかの接続が変えても_同じ時点の内容になる()
    {
        await using var services = CreateServices();
        await services.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct);
        var lists = services.GetRequiredService<ITaskListRepository>();
        var items = services.GetRequiredService<ITaskItemRepository>();
        var before = new TaskList { Name = "前からある", SortKey = "V" };
        await lists.UpsertAsync(before, Ct);

        // リストを読んだ直後に、新しいリストとタスクを足す
        var added = new TaskList { Name = "途中で足した", SortKey = "W" };
        var factory = new InterceptedFactory(DatabasePath, clock, async () =>
        {
            await lists.UpsertAsync(added, Ct);
            await items.UpsertAsync(new TaskItem { ListId = added.Id, Title = "途中", SortKey = "V" }, Ct);
        });

        var snapshot = await new BackupRepository(factory, clock).ReadAllAsync(Ct);

        factory.HasRun.ShouldBeTrue();
        snapshot.Lists.Select(l => l.Id).ShouldBe([before.Id]);
        snapshot.Tasks.ShouldBeEmpty();
        (await items.GetByListAsync(added.Id, Ct)).Count.ShouldBe(1);
    }

    private ServiceProvider CreateServices() => new ServiceCollection()
        .AddSingleton<IClock>(clock)
        .AddKotoListLocalData(DatabasePath)
        .BuildServiceProvider();

    private static Task<KotoListDbContext> OpenAsync(ServiceProvider services) =>
        services.GetRequiredService<IDbContextFactory<KotoListDbContext>>().CreateDbContextAsync(Ct);

    /// <summary>はじめの読み込みが終わった直後に、決めた処理を 1 回だけ行う。</summary>
    private sealed class InterceptedFactory(string path, IClock clock, Func<Task> afterFirstRead)
        : DbCommandInterceptor, IDbContextFactory<KotoListDbContext>
    {
        public bool HasRun { get; private set; }

        public KotoListDbContext CreateDbContext() => new(
            new DbContextOptionsBuilder<KotoListDbContext>().UseSqlite($"Data Source={path}").AddInterceptors(this).Options, clock);

        public override async ValueTask<InterceptionResult> DataReaderClosingAsync(
            DbCommand command, DataReaderClosingEventData eventData, InterceptionResult result)
        {
            if (!HasRun)
            {
                HasRun = true;
                await afterFirstRead();
            }

            return result;
        }
    }
}
