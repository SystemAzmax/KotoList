using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace KotoList.Data.Local;

/// <summary>ローカルの SQLite データベース。</summary>
public sealed class KotoListDbContext(DbContextOptions<KotoListDbContext> options, IClock clock) : DbContext(options)
{
    public DbSet<TaskList> Lists => Set<TaskList>();

    public DbSet<TaskItem> Tasks => Set<TaskItem>();

    public DbSet<TaskStep> Steps => Set<TaskStep>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // 親（リスト・タスク）にも子にも同じ論理削除のフィルターを掛けているので、この警告は出さない
        optionsBuilder.ConfigureWarnings(w =>
            w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite は DateTimeOffset の比較や並べ替えをそのままでは SQL にできないため、数値で保存する
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TaskList>(b =>
        {
            b.ToTable("TaskLists");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).IsRequired();
            b.Property(x => x.SortKey).IsRequired();
            b.HasIndex(x => x.SortKey);
            b.HasIndex(x => new { x.Source, x.SourceId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<TaskItem>(b =>
        {
            b.ToTable("TaskItems");
            b.HasKey(x => x.Id);
            b.Property(x => x.Title).IsRequired();
            b.Property(x => x.SortKey).IsRequired();

            // 繰り返しは値オブジェクトなので、TaskItems テーブルの列として持つ（null なら繰り返しなし）
            b.ComplexProperty(x => x.Recurrence, r =>
            {
                r.Property(p => p.Frequency).HasColumnName("RecurrenceFrequency");
                r.Property(p => p.Interval).HasColumnName("RecurrenceInterval");
                r.Property(p => p.DaysOfWeek).HasColumnName("RecurrenceDaysOfWeek");
            });

            b.HasOne<TaskList>().WithMany().HasForeignKey(x => x.ListId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.ListId, x.SortKey });
            b.HasIndex(x => x.MyDayDate);
            b.HasIndex(x => x.DueDate);
            b.HasIndex(x => new { x.Source, x.SourceId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<TaskStep>(b =>
        {
            b.ToTable("TaskSteps");
            b.HasKey(x => x.Id);
            b.Property(x => x.Title).IsRequired();
            b.Property(x => x.SortKey).IsRequired();
            b.HasOne<TaskItem>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TaskId, x.SortKey });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
    }

    /// <summary>追加・変更したエンティティの作成日時・更新日時を設定する（設計書 5.1）。</summary>
    private void StampTimestamps()
    {
        var now = clock.UtcNow;
        foreach (var entry in ChangeTracker.Entries<SyncEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    if (entry.Entity.CreatedAt == default)
                    {
                        entry.Entity.CreatedAt = now;
                    }

                    entry.Entity.UpdatedAt = now;
                    break;

                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    break;
            }
        }
    }
}
