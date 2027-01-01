using System.Text.Json;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;

namespace KotoList.Core.Backup;

/// <summary>
/// 全データの JSON へのエクスポートと、JSON からのインポート（設計書 7.6）。
/// インポートは今のデータをバックアップの内容で置き換える（足し合わせない）。
/// </summary>
public sealed class BackupService(
    IBackupRepository store, ILocalChangeGate gate, IReminderScheduler reminders, IClock clock)
{
    /// <summary>ファイルの <c>format</c> の値。ことリストのバックアップかどうかの判定に使う。</summary>
    public const string FormatName = "kotolist-backup";

    /// <summary>今の形式の版。これより新しい版のファイルは読まない。</summary>
    public const int CurrentVersion = 1;

    /// <summary>
    /// 全データを JSON のファイルに書き出す。同じフォルダーの一時ファイルに書き、書き終わってから置き換えるので、
    /// 途中で失敗しても、前からあるファイルは変わらない。
    /// </summary>
    /// <returns>書き出した内容。</returns>
    /// <exception cref="InvalidBackupException">書き出しても読み込めないデータがある。</exception>
    public async Task<BackupFile> ExportToFileAsync(string path, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            BackupFile file;
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                file = await ExportAsync(stream, ct).ConfigureAwait(false);
            }

            File.Move(temporary, path, overwrite: true);
            return file;
        }
        catch
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 消せなくても、もとの失敗のほうを知らせる
            }

            throw;
        }
    }

    /// <summary>全データを JSON で書き出す。</summary>
    /// <returns>書き出した内容。</returns>
    /// <exception cref="InvalidBackupException">書き出しても読み込めないデータがある（何も書かない）。</exception>
    public async Task<BackupFile> ExportAsync(Stream destination, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(destination);

        var snapshot = await store.ReadAllAsync(ct).ConfigureAwait(false);
        var exportedAt = clock.UtcNow;
        var document = new BackupDocument
        {
            Format = FormatName,
            Version = CurrentVersion,
            ExportedAt = exportedAt,
            Lists = snapshot.Lists.Select(l => new BackupListRecord
            {
                Id = l.Id,
                Name = l.Name,
                Emoji = l.Emoji,
                Color = l.Color,
                SortKey = l.SortKey,
                IsDefault = l.IsDefault,
                Source = l.Source,
                SourceId = l.SourceId,
                CreatedAt = l.CreatedAt,
            }).ToList(),
            Tasks = snapshot.Tasks.Select(t => new BackupTaskRecord
            {
                Id = t.Id,
                ListId = t.ListId,
                Title = t.Title,
                Note = t.Note,
                IsCompleted = t.IsCompleted,
                CompletedAt = t.CompletedAt,
                IsImportant = t.IsImportant,
                DueDate = t.DueDate,
                ReminderAt = t.ReminderAt,
                Recurrence = t.Recurrence is { } r
                    ? new BackupRecurrenceRecord { Frequency = r.Frequency, Interval = r.Interval, DaysOfWeek = r.DaysOfWeek }
                    : null,
                MyDayDate = t.MyDayDate,
                SortKey = t.SortKey,
                Source = t.Source,
                SourceId = t.SourceId,
                CreatedAt = t.CreatedAt,
            }).ToList(),
            Steps = snapshot.Steps.Select(s => new BackupStepRecord
            {
                Id = s.Id,
                TaskId = s.TaskId,
                Title = s.Title,
                IsCompleted = s.IsCompleted,
                SortKey = s.SortKey,
                CreatedAt = s.CreatedAt,
            }).ToList(),
        };

        // 読み込むときと同じ検査をして、読み込めないバックアップを作らないようにする
        _ = ToSnapshot(document);

        await JsonSerializer.SerializeAsync(destination, document, BackupJsonContext.Default.BackupDocument, ct)
            .ConfigureAwait(false);
        return new BackupFile(exportedAt, snapshot);
    }

    /// <summary>JSON を読み込んで中身を確かめる（まだデータは変えない）。</summary>
    /// <exception cref="InvalidBackupException">ことリストのバックアップでない、新しい版の形式、または壊れている。</exception>
    public async Task<BackupFile> ReadAsync(Stream source, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        BackupDocument? document;
        try
        {
            document = await JsonSerializer.DeserializeAsync(source, BackupJsonContext.Default.BackupDocument, ct)
                .ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            throw new InvalidBackupException(BackupErrorKind.NotBackup, ex);
        }

        if (document?.Format != FormatName)
        {
            throw new InvalidBackupException(BackupErrorKind.NotBackup);
        }

        if (document.Version > CurrentVersion)
        {
            throw new InvalidBackupException(BackupErrorKind.NewerVersion);
        }

        return new BackupFile(document.ExportedAt, ToSnapshot(document));
    }

    /// <summary>
    /// 今のデータをすべて、バックアップの内容に置き換える。リマインダーの通知も予約し直す。
    /// 途中でほかの変更（MCP サーバーを含む）が入らないよう、<see cref="ILocalChangeGate"/> の中で行う。
    /// </summary>
    public async Task RestoreAsync(BackupFile file, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        await gate.RunExclusiveAsync(
            async () =>
            {
                await store.ReplaceAllAsync(file.Snapshot, ct).ConfigureAwait(false);

                var now = clock.UtcNow;
                await reminders.RescheduleAllAsync(
                    file.Snapshot.Tasks.Where(t => !t.IsCompleted && t.ReminderAt > now).ToList()).ConfigureAwait(false);
                return true;
            },
            ct).ConfigureAwait(false);
    }

    /// <summary>ファイルの内容をエンティティにする。足りない値や、つながりの切れたデータがあれば壊れているとみなす。</summary>
    private static BackupSnapshot ToSnapshot(BackupDocument document)
    {
        var ids = new HashSet<Guid>();
        var hasDefault = false;

        var lists = new List<TaskList>();
        foreach (var l in document.Lists ?? [])
        {
            lists.Add(new TaskList
            {
                Id = RequireNewId(l.Id, ids),
                Name = Require(l.Name),
                Emoji = l.Emoji,
                Color = l.Color,
                SortKey = Require(l.SortKey),

                // 既定のリストは 1 つだけにする
                IsDefault = l.IsDefault && !hasDefault,
                Source = l.Source,
                SourceId = l.SourceId,
                CreatedAt = l.CreatedAt,
            });
            hasDefault |= l.IsDefault;
        }

        var listIds = lists.Select(l => l.Id).ToHashSet();
        var tasks = new List<TaskItem>();
        foreach (var t in document.Tasks ?? [])
        {
            tasks.Add(new TaskItem
            {
                Id = RequireNewId(t.Id, ids),
                ListId = listIds.Contains(t.ListId) ? t.ListId : throw Corrupted(),
                Title = Require(t.Title),
                Note = t.Note,
                IsCompleted = t.IsCompleted,
                CompletedAt = t.CompletedAt,
                IsImportant = t.IsImportant,
                DueDate = t.DueDate,
                ReminderAt = t.ReminderAt?.ToUniversalTime(),
                Recurrence = t.Recurrence is { } r
                    ? new RecurrenceRule(r.Frequency, Math.Max(1, r.Interval), r.DaysOfWeek)
                    : null,
                MyDayDate = t.MyDayDate,
                SortKey = Require(t.SortKey),
                Source = t.Source,
                SourceId = t.SourceId,
                CreatedAt = t.CreatedAt,
            });
        }

        var taskIds = tasks.Select(t => t.Id).ToHashSet();
        var steps = new List<TaskStep>();
        foreach (var s in document.Steps ?? [])
        {
            steps.Add(new TaskStep
            {
                Id = RequireNewId(s.Id, ids),
                TaskId = taskIds.Contains(s.TaskId) ? s.TaskId : throw Corrupted(),
                Title = Require(s.Title),
                IsCompleted = s.IsCompleted,
                SortKey = Require(s.SortKey),
                CreatedAt = s.CreatedAt,
            });
        }

        return new BackupSnapshot(lists, tasks, steps);
    }

    private static Guid RequireNewId(Guid id, HashSet<Guid> seen) =>
        id != Guid.Empty && seen.Add(id) ? id : throw Corrupted();

    private static string Require(string? value) => value ?? throw Corrupted();

    private static InvalidBackupException Corrupted() => new(BackupErrorKind.Corrupted);
}

/// <summary>バックアップのファイル（書き出した、または読み込んだもの）。</summary>
public sealed class BackupFile(DateTimeOffset exportedAt, BackupSnapshot snapshot)
{
    /// <summary>書き出した日時（UTC）。</summary>
    public DateTimeOffset ExportedAt { get; } = exportedAt;

    /// <summary>中身。</summary>
    public BackupSnapshot Snapshot { get; } = snapshot;

    public int ListCount => Snapshot.Lists.Count;

    public int TaskCount => Snapshot.Tasks.Count;
}

/// <summary>バックアップとして読めなかった理由。</summary>
public enum BackupErrorKind
{
    /// <summary>ことリストのバックアップのファイルではない（JSON でない、形式が違う）。</summary>
    NotBackup,

    /// <summary>このアプリより新しい版で書き出したファイル。</summary>
    NewerVersion,

    /// <summary>必要な値が無い、または ID の重複やつながりの切れたデータがある。</summary>
    Corrupted,
}

/// <summary>バックアップとして読めないファイルだった。</summary>
public sealed class InvalidBackupException : Exception
{
    public InvalidBackupException()
        : this(BackupErrorKind.NotBackup)
    {
    }

    public InvalidBackupException(string message)
        : base(message)
    {
    }

    public InvalidBackupException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public InvalidBackupException(BackupErrorKind kind, Exception? innerException = null)
        : base($"バックアップのファイルとして読めません: {kind}", innerException)
    {
        Kind = kind;
    }

    /// <summary>読めなかった理由。</summary>
    public BackupErrorKind Kind { get; }
}
