using KotoList.Core.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Data.Local.Tests;

/// <summary>
/// SQLite のインメモリ データベース（設計書 12 章）。接続を開いている間だけデータが残る。
/// マイグレーションを適用して作るので、マイグレーションの確認も兼ねる。
/// </summary>
internal sealed class TestDatabase : IDbContextFactory<KotoListDbContext>, IAsyncDisposable
{
    private readonly SqliteConnection connection;
    private readonly DbContextOptions<KotoListDbContext> options;

    private TestDatabase(IClock clock)
    {
        Clock = clock;
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        options = new DbContextOptionsBuilder<KotoListDbContext>().UseSqlite(connection).Options;
    }

    public IClock Clock { get; }

    public static async Task<TestDatabase> CreateAsync(IClock clock)
    {
        var db = new TestDatabase(clock);
        await using var context = db.CreateDbContext();
        await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
        return db;
    }

    public KotoListDbContext CreateDbContext() => new(options, Clock);

    public async ValueTask DisposeAsync() => await connection.DisposeAsync();
}

/// <summary>時刻を固定する <see cref="IClock"/>。</summary>
internal sealed class TestClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 10, 3, 0, 0, TimeSpan.Zero);

    public DateOnly Today { get; set; } = new(2026, 12, 10);
}
