using KotoList.Data.Local;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace KotoList.Mcp.Tests;

/// <summary>データベースが無い・形が違うときに、何も作らず何も変えないことを確かめる（設計メモ 3 章）。</summary>
public class DatabaseReadinessTests
{
    [Fact]
    public async Task データベースが無い_作らずにアプリの起動を案内し起動したあとは使える()
    {
        await using var test = await McpTestServer.StartAsync(createDatabase: false);

        (await test.CallErrorAsync("list_lists")).ShouldBe(Messages.DatabaseNotReady);
        Directory.GetFileSystemEntries(Path.GetDirectoryName(test.DatabasePath)!).ShouldBeEmpty();

        await test.App.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(TestContext.Current.CancellationToken);
        await test.AddListAsync("仕事", "a");
        (await test.CallTextAsync("list_lists")).ShouldContain("仕事");
    }

    [Fact]
    public async Task 形が古い_使わずマイグレーションもしない()
    {
        await using var test = await McpTestServer.StartAsync(createDatabase: false);
        await using var db = await OpenAppDatabaseAsync(test);
        var previous = db.Database.GetMigrations().SkipLast(1).Last();
        await db.GetService<IMigrator>().MigrateAsync(previous, cancellationToken: TestContext.Current.CancellationToken);

        (await test.CallErrorAsync("list_lists")).ShouldBe(Messages.DatabaseNotReady);

        (await db.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken)).Last().ShouldBe(previous);
    }

    [Fact]
    public async Task 形が新しい_使わない()
    {
        await using var test = await McpTestServer.StartAsync();
        await using var db = await OpenAppDatabaseAsync(test);
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('99990101000000_Future', '99.0.0')",
            TestContext.Current.CancellationToken);

        (await test.CallErrorAsync("list_lists")).ShouldBe(Messages.DatabaseNotReady);
    }

    [Fact]
    public async Task データベースが無い_書くツールも何も作らない()
    {
        await using var test = await McpTestServer.StartAsync(createDatabase: false);

        (await test.CallErrorAsync("create_task", new { title = "牛乳" })).ShouldBe(Messages.DatabaseNotReady);
        (await test.CallErrorAsync("create_list", new { name = "買い物" })).ShouldBe(Messages.DatabaseNotReady);

        Directory.GetFileSystemEntries(Path.GetDirectoryName(test.DatabasePath)!).ShouldBeEmpty();
    }

    [Fact]
    public async Task 形が新しい_書くツールは何も変えない()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("仕事", "a", isDefault: true);
        await using var db = await OpenAppDatabaseAsync(test);
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('99990101000000_Future', '99.0.0')",
            TestContext.Current.CancellationToken);

        (await test.CallErrorAsync("create_task", new { title = "牛乳" })).ShouldBe(Messages.DatabaseNotReady);
        (await test.CallErrorAsync("rename_list", new { listId = list.Id.ToString(), name = "変えた" })).ShouldBe(Messages.DatabaseNotReady);

        (await db.Tasks.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        (await db.Lists.SingleAsync(TestContext.Current.CancellationToken)).Name.ShouldBe("仕事");
    }

    [Fact]
    public async Task アプリが書き込みの途中_待たずに書き込む前の内容を読める()
    {
        await using var test = await McpTestServer.StartAsync();
        var list = await test.AddListAsync("変える前", "a");
        await using var db = await OpenAppDatabaseAsync(test);
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Lists.Where(l => l.Id == list.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.Name, "変えた後"), TestContext.Current.CancellationToken);

        (await test.CallTextAsync("list_lists")).ShouldContain("変える前");

        await transaction.CommitAsync(TestContext.Current.CancellationToken);
        (await test.CallTextAsync("list_lists")).ShouldContain("変えた後");
    }

    private static async Task<KotoListDbContext> OpenAppDatabaseAsync(McpTestServer test) =>
        await test.App.GetRequiredService<IDbContextFactory<KotoListDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
}
