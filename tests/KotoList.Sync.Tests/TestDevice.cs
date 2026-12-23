using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using KotoList.Data.Local;
using KotoList.Data.Local.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KotoList.Sync.Tests;

/// <summary>
/// 同期のテストで使う 1 台の端末（同期の形式 6 章）。SQLite のインメモリ データベースと、端末の ID を覚えるファイルを持つ。
/// 同期フォルダーは、ほかの端末と同じ一時フォルダーを使う。
/// </summary>
internal sealed class TestDevice : IDbContextFactory<KotoListDbContext>, IAsyncDisposable
{
    private readonly SqliteConnection connection;
    private readonly DbContextOptions<KotoListDbContext> options;

    private TestDevice(string syncFolder, string stateFile, TestClock clock)
    {
        Clock = clock;
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        options = new DbContextOptionsBuilder<KotoListDbContext>().UseSqlite(connection).Options;

        Lists = new TaskListRepository(this, clock);
        Items = new TaskItemRepository(this, clock);
        Steps = new TaskStepRepository(this, clock);
        Repository = new SyncRepository(this);
        Tasks = new TaskService(Lists, Items, Steps, Reminders, clock);
        StateStore = new SyncDeviceStateStore(stateFile, () => "pc-" + Path.GetFileName(stateFile));
        Sync = new SyncService(Repository, StateStore, Tasks, Reminders, clock, Locate);
        FolderPath = syncFolder;
    }

    public TestClock Clock { get; }

    public TaskListRepository Lists { get; }

    public TaskItemRepository Items { get; }

    public TaskStepRepository Steps { get; }

    public SyncRepository Repository { get; }

    public TaskService Tasks { get; }

    public SyncDeviceStateStore StateStore { get; }

    public SyncService Sync { get; }

    public RecordingReminders Reminders { get; } = new();

    /// <summary>OneDrive の同期フォルダーの場所（null にすると OneDrive が無いことになる）。</summary>
    public string? FolderPath { get; set; }

    /// <summary>iCloud Drive の同期フォルダーの場所（null にすると、ことリストのフォルダーがまだ無いことになる）。</summary>
    public string? ICloudFolderPath { get; set; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>端末を作り、既定のリストを用意する（アプリの起動と同じ）。</summary>
    public static async Task<TestDevice> CreateAsync(string syncFolder, string stateFile, TestClock clock, string defaultListName = "タスク")
    {
        var device = new TestDevice(syncFolder, stateFile, clock);
        await using (var db = device.CreateDbContext())
        {
            await db.Database.MigrateAsync(Ct);
        }

        await device.Tasks.EnsureDefaultListAsync(defaultListName, Ct);
        return device;
    }

    public KotoListDbContext CreateDbContext() => new(options, Clock);

    /// <summary>同期をオンにして同期する。</summary>
    public async Task<SyncOutcome> EnableAndSyncAsync(SyncRequest? request = null, SyncTarget target = SyncTarget.OneDrive)
    {
        await Sync.EnableAsync(target, Ct);
        return await SyncAsync(request);
    }

    public Task<SyncOutcome> SyncAsync(SyncRequest? request = null) => Sync.SyncAsync(request ?? new SyncRequest(), Ct);

    /// <summary>今あるリスト（並び順）。</summary>
    public async Task<IReadOnlyList<TaskList>> GetListsAsync() => await Lists.GetAllAsync(Ct);

    /// <summary>今あるすべてのタスク。</summary>
    public async Task<IReadOnlyList<TaskItem>> GetTasksAsync() =>
        (await Repository.ReadAllAsync(Ct)).Tasks.Select(r => r.Task).Where(t => !t.IsDeleted).ToList();

    private SyncLocation Locate(SyncTarget target) => target == SyncTarget.ICloudDrive
        ? ICloudFolderPath is { } icloud ? SyncLocation.At(icloud) : SyncLocation.Unavailable(SyncOutcomeKind.ICloudFolderNotFound)
        : FolderPath is { } oneDrive ? SyncLocation.At(oneDrive) : SyncLocation.Unavailable(SyncOutcomeKind.OneDriveNotFound);

    public async ValueTask DisposeAsync() => await connection.DisposeAsync();
}

/// <summary>時刻を変えられる <see cref="IClock"/>。</summary>
internal sealed class TestClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 10, 3, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    /// <summary>時刻を進める。</summary>
    public void Advance(TimeSpan span) => UtcNow += span;
}

/// <summary>予約と取り消しを記録する <see cref="IReminderScheduler"/>。</summary>
internal sealed class RecordingReminders : IReminderScheduler
{
    public HashSet<Guid> Scheduled { get; } = [];

    public List<Guid> Cancelled { get; } = [];

    public Task ScheduleAsync(TaskItem item)
    {
        Scheduled.Add(item.Id);
        return Task.CompletedTask;
    }

    public Task CancelAsync(Guid taskId)
    {
        Scheduled.Remove(taskId);
        Cancelled.Add(taskId);
        return Task.CompletedTask;
    }

    public Task RescheduleAllAsync(IEnumerable<TaskItem> items)
    {
        Scheduled.Clear();
        foreach (var item in items)
        {
            Scheduled.Add(item.Id);
        }

        return Task.CompletedTask;
    }
}
