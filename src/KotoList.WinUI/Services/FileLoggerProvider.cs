using System.Globalization;
using System.Text;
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
    /// <summary>ログを残す日数。</summary>
    private const int RetentionDays = 7;

    private readonly string directory;
    private readonly LogLevel minimumLevel;
    private readonly Lock writeLock = new();

    public FileLoggerProvider(string directory, LogLevel minimumLevel)
    {
        this.directory = directory;
        this.minimumLevel = minimumLevel;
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
            text.AppendLine(exception.ToString());
        }

        var path = Path.Combine(directory, $"kotolist-{now:yyyyMMdd}.log");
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
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("kotolist-*.log"))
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
            if (IsEnabled(logLevel))
            {
                provider.Write(logLevel, category, formatter(state, exception), exception);
            }
        }
    }
}
