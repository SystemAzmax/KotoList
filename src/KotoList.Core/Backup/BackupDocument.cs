using System.Text.Json.Serialization;
using KotoList.Core.Models;

namespace KotoList.Core.Backup;

// バックアップの JSON ファイルの形式（設計書 7.6）。
// エンティティをそのまま書き出さず、この型を通す（エンティティを変えても、ファイルの形式が勝手に変わらないように）。
// 形式を変えるときは BackupService.CurrentVersion を上げ、古い版も読めるようにする。

/// <summary>バックアップのファイル全体。</summary>
internal sealed class BackupDocument
{
    /// <summary>ことリストのバックアップであることを示す値（<see cref="BackupService.FormatName"/>）。</summary>
    public string? Format { get; set; }

    /// <summary>形式の版（<see cref="BackupService.CurrentVersion"/>）。</summary>
    public int Version { get; set; }

    /// <summary>書き出した日時（UTC）。</summary>
    public DateTimeOffset ExportedAt { get; set; }

    public List<BackupListRecord>? Lists { get; set; }

    public List<BackupTaskRecord>? Tasks { get; set; }

    public List<BackupStepRecord>? Steps { get; set; }
}

internal sealed class BackupListRecord
{
    public Guid Id { get; set; }

    public string? Name { get; set; }

    public string? Emoji { get; set; }

    public string? Color { get; set; }

    public string? SortKey { get; set; }

    public bool IsDefault { get; set; }

    public string? Source { get; set; }

    public string? SourceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class BackupTaskRecord
{
    public Guid Id { get; set; }

    public Guid ListId { get; set; }

    public string? Title { get; set; }

    public string? Note { get; set; }

    public bool IsCompleted { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public bool IsImportant { get; set; }

    public DateOnly? DueDate { get; set; }

    public DateTimeOffset? ReminderAt { get; set; }

    public BackupRecurrenceRecord? Recurrence { get; set; }

    public DateOnly? MyDayDate { get; set; }

    public string? SortKey { get; set; }

    public string? Source { get; set; }

    public string? SourceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class BackupRecurrenceRecord
{
    public RecurrenceFrequency Frequency { get; set; }

    public int Interval { get; set; } = 1;

    public DaysOfWeek DaysOfWeek { get; set; }
}

internal sealed class BackupStepRecord
{
    public Guid Id { get; set; }

    public Guid TaskId { get; set; }

    public string? Title { get; set; }

    public bool IsCompleted { get; set; }

    public string? SortKey { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>JSON の読み書き（ソース生成。トリミングしても動くように）。</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(BackupDocument))]
internal sealed partial class BackupJsonContext : JsonSerializerContext;
