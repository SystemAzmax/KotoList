using System.Globalization;
using System.Text;
using KotoList.Core.Services;
using Microsoft.Extensions.Logging;

namespace KotoList.WinUI.Services;

/// <summary>
/// ログをローカルのファイルに書く（設計書 11 章）。1 日 1 ファイルで、古いファイルは消す。
/// </summary>
/// <remarks>
/// 個人情報やタスクの本文は記録しない。ログのメッセージには ID や件数だけを入れること。
/// </remarks>
public sealed class FileLoggerProvider : ILoggerProvider
{
    /// <summary>MCP サーバーのログのファイル名の先頭。アプリとは別のプロセスで動くので、ファイルを分ける。</summary>
    public const string McpPrefix = "kotolist-mcp";

    private const string AppPrefix = "kotolist";

    /// <summary>ログを残す日数。</summary>
    private const int RetentionDays = 7;

    private static readonly string UserProfilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private readonly string directory;
    private readonly LogLevel minimumLevel;
    private readonly string prefix;
    private readonly Func<string, string, Exception?, bool>? isIgnored;
    private readonly Lock writeLock = new();

    /// <param name="isIgnored">書かなくてよいログか（分類、文、例外を渡す）。</param>
    public FileLoggerProvider(
        string directory, LogLevel minimumLevel, string prefix = AppPrefix, Func<string, string, Exception?, bool>? isIgnored = null)
    {
        this.directory = directory;
        this.minimumLevel = minimumLevel;
        this.prefix = prefix;
        this.isIgnored = isIgnored;
        Directory.CreateDirectory(directory);
        DeleteOldFiles();
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
    }

    private void Write(LogLevel level, string category, string message, Exception? exception)
    {
        var now = DateTimeOffset.Now;
        var text = new StringBuilder()
            .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
            .Append(" [").Append(ShortName(level)).Append("] ")
            .Append(category).Append(": ")
            .AppendLine(message);
        if (exception is not null)
        {
            text.AppendLine(LogText.HideUserProfile(exception.ToString(), UserProfilePath));
        }

        var path = Path.Combine(directory, $"{prefix}-{now:yyyyMMdd}.log");
        try
        {
            lock (writeLock)
            {
                File.AppendAllText(path, text.ToString(), Encoding.UTF8);
            }
        }
        catch (IOException)
        {
            // ログが書けなくても、アプリの動作は止めない
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void DeleteOldFiles()
    {
        var limit = DateTime.Now.AddDays(-RetentionDays);
        // アプリからは、MCP サーバーのログ（kotolist-mcp-*.log）も一緒に消す
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles($"{prefix}-*.log"))
        {
            if (file.LastWriteTime < limit)
            {
                try
                {
                    file.Delete();
                }
                catch (IOException)
                {
                }
            }
        }
    }

    private static string ShortName(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "???",
    };

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= provider.minimumLevel;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            if (provider.isIgnored?.Invoke(category, message, exception) != true)
            {
                provider.Write(logLevel, category, message, exception);
            }
        }
    }
}
