using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using KotoList.Core.Domain;
using KotoList.Core.Import;
using KotoList.Core.Models;
using Microsoft.Graph.Models;
using GraphTaskStatus = Microsoft.Graph.Models.TaskStatus;

namespace KotoList.Import.MsTodo;

/// <summary>
/// Graph の To Do のデータを、ことリストのモデルに変換する（設計書 9.2 の対応表）。
/// 通信を伴わないので、Graph のレスポンスのサンプルから単体テストできる。
/// </summary>
public static partial class MsTodoMapper
{
    /// <summary>To Do のタスクを <see cref="TaskItem"/> にする。</summary>
    /// <param name="source">To Do のタスク。</param>
    /// <param name="listId">取り込み先のリストの ID。</param>
    /// <param name="sortKey">並び順のキー。</param>
    /// <param name="localZone">期限の日付を求めるタイムゾーン（通常は <see cref="TimeZoneInfo.Local"/>）。</param>
    /// <param name="warnings">警告の追加先。</param>
    public static TaskItem ToTaskItem(
        TodoTask source,
        Guid listId,
        string sortKey,
        TimeZoneInfo localZone,
        ICollection<ImportWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(warnings);

        var title = source.Title ?? "";
        var item = new TaskItem
        {
            // 2 台の PC で同じタスクを取り込んでも同じ ID になるよう、To Do の ID から決める（同期の形式 3.7）
            Id = source.Id is null ? Guid.CreateVersion7() : DeterministicId.ForImportedTask(TaskSources.MicrosoftToDo, source.Id),
            ListId = listId,
            Title = title,
            Note = ToNote(source.Body),
            IsCompleted = source.Status == GraphTaskStatus.Completed,
            CompletedAt = TryToUtc(source.CompletedDateTime, title, warnings),
            IsImportant = source.Importance == Importance.High,
            DueDate = TryToLocalDate(source.DueDateTime, localZone, title, warnings),
            ReminderAt = source.IsReminderOn == true ? TryToUtc(source.ReminderDateTime, title, warnings) : null,
            SortKey = sortKey,
            Source = TaskSources.MicrosoftToDo,
            SourceId = source.Id,

            // 作成日時は To Do の値を引き継ぐ（無ければ保存したときの日時になる）
            CreatedAt = source.CreatedDateTime?.ToUniversalTime() ?? default,
        };

        if (source.Recurrence is not null)
        {
            item.Recurrence = ToRecurrence(source.Recurrence);
            if (item.Recurrence is null)
            {
                warnings.Add(new ImportWarning(
                    ImportWarningKind.UnsupportedRecurrence,
                    title,
                    source.Recurrence.Pattern?.Type?.ToString()));
            }
        }

        return item;
    }

    /// <summary>To Do のステップ（checklistItem）を <see cref="TaskStep"/> にする。</summary>
    public static TaskStep ToStep(ChecklistItem source, Guid taskId, string sortKey)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new TaskStep
        {
            TaskId = taskId,
            Title = source.DisplayName ?? "",
            IsCompleted = source.IsChecked == true,
            SortKey = sortKey,
            CreatedAt = source.CreatedDateTime?.ToUniversalTime() ?? default,
        };
    }

    /// <summary>
    /// 繰り返しを変換する。対応していないパターン（「第 2 火曜日」などの相対指定）は null を返す。
    /// </summary>
    public static RecurrenceRule? ToRecurrence(PatternedRecurrence? recurrence)
    {
        var pattern = recurrence?.Pattern;
        if (pattern?.Type is null)
        {
            return null;
        }

        var interval = Math.Max(1, pattern.Interval ?? 1);
        return pattern.Type switch
        {
            RecurrencePatternType.Daily => new RecurrenceRule(RecurrenceFrequency.Daily, interval),
            RecurrencePatternType.Weekly => new RecurrenceRule(RecurrenceFrequency.Weekly, interval, ToDaysOfWeek(pattern.DaysOfWeek)),
            RecurrencePatternType.AbsoluteMonthly => new RecurrenceRule(RecurrenceFrequency.Monthly, interval),
            RecurrencePatternType.AbsoluteYearly => new RecurrenceRule(RecurrenceFrequency.Yearly, interval),
            _ => null,
        };
    }

    /// <summary>
    /// 期限（Graph の日時＋タイムゾーン）を日付にする。
    /// </summary>
    /// <remarks>
    /// To Do の期限は日付だけだが、Graph では日時で返る。取り込み元のタイムゾーンでちょうど 0 時なら
    /// その日付をそのまま使い、そうでなければ <paramref name="localZone"/> に変換した日付を使う。
    /// （実際の Graph の返し方は M4 で実データを使って要確認）
    /// </remarks>
    /// <exception cref="FormatException">日時やタイムゾーンを読み取れない。</exception>
    public static DateOnly? ToLocalDate(DateTimeTimeZone? value, TimeZoneInfo localZone)
    {
        ArgumentNullException.ThrowIfNull(localZone);
        if (string.IsNullOrEmpty(value?.DateTime))
        {
            return null;
        }

        var dateTime = ParseDateTime(value.DateTime);
        if (dateTime.TimeOfDay == TimeSpan.Zero)
        {
            return DateOnly.FromDateTime(dateTime);
        }

        var local = TimeZoneInfo.ConvertTime(dateTime, FindTimeZone(value.TimeZone), localZone);
        return DateOnly.FromDateTime(local);
    }

    /// <summary>Graph の日時＋タイムゾーンを UTC の日時にする。</summary>
    /// <exception cref="FormatException">日時やタイムゾーンを読み取れない。</exception>
    public static DateTimeOffset? ToUtc(DateTimeTimeZone? value)
    {
        if (string.IsNullOrEmpty(value?.DateTime))
        {
            return null;
        }

        var dateTime = ParseDateTime(value.DateTime);
        var utc = TimeZoneInfo.ConvertTimeToUtc(dateTime, FindTimeZone(value.TimeZone));
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }

    /// <summary>メモの本文をテキストにする（HTML ならタグを除く）。空ならメモなし。</summary>
    public static string? ToNote(ItemBody? body)
    {
        var content = body?.Content;
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var text = body!.ContentType == BodyType.Html ? HtmlToText(content) : content.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>HTML をテキストにする（改行になるタグは改行にし、ほかのタグは除く）。</summary>
    public static string HtmlToText(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        var text = LineBreakTagRegex().Replace(html, "\n");
        text = TagRegex().Replace(text, "");
        text = WebUtility.HtmlDecode(text).Replace("\r\n", "\n", StringComparison.Ordinal).Replace(' ', ' ');
        text = ExtraBlankLinesRegex().Replace(text, "\n\n");
        return text.Trim();
    }

    private static DaysOfWeek ToDaysOfWeek(List<DayOfWeekObject?>? days)
    {
        var result = DaysOfWeek.None;
        foreach (var day in days ?? [])
        {
            if (day is not null && Enum.TryParse<DayOfWeek>(day.Value.ToString(), ignoreCase: true, out var dow))
            {
                result |= dow.ToFlag();
            }
        }

        return result;
    }

    private static DateOnly? TryToLocalDate(DateTimeTimeZone? value, TimeZoneInfo localZone, string title, ICollection<ImportWarning> warnings)
    {
        try
        {
            return ToLocalDate(value, localZone);
        }
        catch (FormatException)
        {
            warnings.Add(new ImportWarning(ImportWarningKind.InvalidDateTime, title, $"{value?.DateTime} {value?.TimeZone}"));
            return null;
        }
    }

    private static DateTimeOffset? TryToUtc(DateTimeTimeZone? value, string title, ICollection<ImportWarning> warnings)
    {
        try
        {
            return ToUtc(value);
        }
        catch (FormatException)
        {
            warnings.Add(new ImportWarning(ImportWarningKind.InvalidDateTime, title, $"{value?.DateTime} {value?.TimeZone}"));
            return null;
        }
    }

    private static DateTime ParseDateTime(string value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var result)
            ? DateTime.SpecifyKind(result, DateTimeKind.Unspecified)
            : throw new FormatException($"日時を読み取れません: {value}");

    private static TimeZoneInfo FindTimeZone(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Equals("UTC", StringComparison.OrdinalIgnoreCase))
        {
            return TimeZoneInfo.Utc;
        }

        // Windows 形式（"Tokyo Standard Time"）と IANA 形式（"Asia/Tokyo"）のどちらも受け付ける
        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            ? zone
            : throw new FormatException($"タイムゾーンを読み取れません: {id}");
    }

    [GeneratedRegex(@"<\s*(br|/p|/div|/li)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTagRegex();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExtraBlankLinesRegex();
}
