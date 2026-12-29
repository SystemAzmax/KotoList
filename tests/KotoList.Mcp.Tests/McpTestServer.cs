using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Text.Json;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using KotoList.Data.Local;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using NSubstitute;

namespace KotoList.Mcp.Tests;

/// <summary>
/// 本物のデータベースのファイル（一時フォルダー）と、メモリの中でつないだ MCP サーバーとクライアント。
/// アプリの側と MCP サーバーの側を、別のプロセスのときと同じように、別々に作る。
/// </summary>
internal sealed class McpTestServer : IAsyncDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("kotolist-mcp-").FullName;
    private readonly CancellationTokenSource stopping = new();
    private readonly ServiceProvider app;
    private readonly ServiceProvider server;
    private readonly Task running;

    private McpTestServer(TimeSpan? lockTimeout)
    {
        Entitlement.GetLicenseAsync().Returns(AiToolsLicenseState.Licensed);
        app = new ServiceCollection()
            .AddSingleton<IClock>(Clock)
            .AddSingleton(Substitute.For<IReminderScheduler>())
            .AddSingleton<TaskService>()
            .AddKotoListLocalData(DatabasePath)
            .BuildServiceProvider();

        var toServer = new Pipe();
        var toClient = new Pipe();
        var services = new ServiceCollection()
            .AddLogging(b => b.AddProvider(Logs))
            .AddSingleton<IClock>(Clock)
            .AddSingleton(Settings)
            .AddSingleton(Entitlement)
            .AddSingleton<IReminderScheduler>(Reminders)
            .AddSingleton<TaskService>()
            .AddKotoListLocalData(DatabasePath, createIfMissing: false);
        if (lockTimeout is { } timeout)
        {
            services.AddSingleton<IDataLock>(new FileDataLock(DatabasePath + ".lock", timeout));
        }

        services.AddKotoListMcpServer("1.2.3").WithStreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream());
        server = services.BuildServiceProvider();
        running = server.GetRequiredService<McpServer>().RunAsync(stopping.Token);
        Transport = new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream());
    }

    public TestClock Clock { get; } = new();

    public IAppSettings Settings { get; } = Substitute.For<IAppSettings>();

    /// <summary>書くツールを使えるかの判定（はじめは「使える」）。</summary>
    public IAiToolsEntitlement Entitlement { get; } = Substitute.For<IAiToolsEntitlement>();

    /// <summary>MCP サーバーの側の、警告以上のログ。</summary>
    public LogCollector Logs { get; } = new();

    /// <summary>MCP サーバーの側の、通知の予約。</summary>
    public IReminderScheduler Reminders { get; } = Substitute.For<IReminderScheduler>();

    public string DatabasePath => Path.Combine(directory, "kotolist.db");

    public McpClient Client { get; private set; } = null!;

    public IServiceProvider App => app;

    public IServiceProvider Server => server;

    private StreamClientTransport Transport { get; }

    public static async Task<McpTestServer> StartAsync(bool createDatabase = true, TimeSpan? lockTimeout = null)
    {
        var test = new McpTestServer(lockTimeout);
        if (createDatabase)
        {
            await test.App.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(TestContext.Current.CancellationToken);
        }

        test.Client = await McpClient.CreateAsync(test.Transport, cancellationToken: TestContext.Current.CancellationToken);
        return test;
    }

    public async Task<TaskList> AddListAsync(string name, string sortKey, bool isDefault = false)
    {
        var list = new TaskList { Name = name, SortKey = sortKey, IsDefault = isDefault };
        await App.GetRequiredService<ITaskListRepository>().UpsertAsync(list, TestContext.Current.CancellationToken);
        return list;
    }

    public async Task<TaskItem> AddTaskAsync(TaskList list, string title, string sortKey, Action<TaskItem>? change = null)
    {
        var item = new TaskItem { ListId = list.Id, Title = title, SortKey = sortKey };
        change?.Invoke(item);
        await App.GetRequiredService<ITaskItemRepository>().UpsertAsync(item, TestContext.Current.CancellationToken);
        return item;
    }

    public async Task<CallToolResult> CallAsync(string tool, object? arguments = null) =>
        await Client.CallToolAsync(
            tool,
            arguments?.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(arguments)),
            cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>成功するはずのツールを呼び、返した文字列を返す。</summary>
    public async Task<string> CallTextAsync(string tool, object? arguments = null)
    {
        var result = await CallAsync(tool, arguments);
        var text = result.Content.OfType<TextContentBlock>().Single().Text;
        (result.IsError ?? false).ShouldBeFalse(text);
        return text;
    }

    public async Task<JsonElement> CallJsonAsync(string tool, object? arguments = null) =>
        JsonDocument.Parse(await CallTextAsync(tool, arguments)).RootElement;

    /// <summary>失敗するはずのツールを呼び、エラーの文を返す。</summary>
    public async Task<string> CallErrorAsync(string tool, object? arguments = null)
    {
        var result = await CallAsync(tool, arguments);
        result.IsError.ShouldBe(true);
        return result.Content.OfType<TextContentBlock>().Single().Text;
    }

    public async ValueTask DisposeAsync()
    {
        if (Client is not null)
        {
            await Client.DisposeAsync();
        }

        await stopping.CancelAsync();
        try
        {
            await running;
        }
        catch (OperationCanceledException)
        {
        }

        await server.DisposeAsync();
        await app.DisposeAsync();
        stopping.Dispose();
        SqliteConnection.ClearAllPools();
        Directory.Delete(directory, recursive: true);
    }
}

/// <summary>警告以上のログを集める。</summary>
internal sealed class LogCollector : ILoggerProvider
{
    public ConcurrentQueue<(string Category, string Message, Exception? Exception)> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class Logger(LogCollector owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                owner.Entries.Enqueue((category, formatter(state, exception), exception));
            }
        }
    }
}

/// <summary>時刻を固定する <see cref="IClock"/>。</summary>
internal sealed class TestClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 29, 3, 0, 0, TimeSpan.Zero);

    public DateOnly Today { get; set; } = new(2026, 12, 29);
}
