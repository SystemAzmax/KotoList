using KotoList.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KotoList.Data.Local;

/// <summary>
/// dotnet ef でマイグレーションを作るときだけ使う。アプリの実行時には使わない。
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<KotoListDbContext>
{
    public KotoListDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<KotoListDbContext>()
            .UseSqlite("Data Source=design-time.db")
            .Options;
        return new KotoListDbContext(options, new SystemClock());
    }
}
