using KotoList.Core.Models;

namespace KotoList.Core.Domain;

/// <summary>繰り返しの次回の日付を求める。</summary>
public static class RecurrenceCalculator
{
    /// <summary>週の始まり（「隔週」の数え方に使う）。</summary>
    public const DayOfWeek FirstDayOfWeek = DayOfWeek.Sunday;

    /// <summary>
    /// <paramref name="current"/> の次の回の日付を返す。
    /// </summary>
    /// <param name="rule">繰り返しの規則。</param>
    /// <param name="current">今回の日付（期限。期限が無ければ完了した日）。</param>
    public static DateOnly GetNextDate(RecurrenceRule rule, DateOnly current)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var interval = Math.Max(1, rule.Interval);

        return rule.Frequency switch
        {
            RecurrenceFrequency.Daily => current.AddDays(interval),
            RecurrenceFrequency.Weekly => GetNextWeekly(current, interval, rule.DaysOfWeek),
            // 月末を超える日は、その月の末日にする（1/31 → 2/28）
            RecurrenceFrequency.Monthly => current.AddMonths(interval),
            RecurrenceFrequency.Yearly => current.AddYears(interval),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule.Frequency, "対応していない頻度です。"),
        };
    }

    /// <summary>
    /// <paramref name="current"/> の次の回の日付を返す。扱える日付の範囲（9999-12-31 まで）を越えるときは null。
    /// </summary>
    public static DateOnly? TryGetNextDate(RecurrenceRule rule, DateOnly current)
    {
        ArgumentNullException.ThrowIfNull(rule);
        try
        {
            return GetNextDate(rule, current);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException && Enum.IsDefined(rule.Frequency))
        {
            return null;
        }
    }

    private static DateOnly GetNextWeekly(DateOnly current, int interval, DaysOfWeek days)
    {
        if (days == DaysOfWeek.None)
        {
            return current.AddDays(checked(7 * interval));
        }

        // 同じ週の、今回より後の曜日
        var weekStart = StartOfWeek(current);
        for (var date = current.AddDays(1); date < weekStart.AddDays(7); date = date.AddDays(1))
        {
            if (days.Contains(date.DayOfWeek))
            {
                return date;
            }
        }

        // 無ければ interval 週後の週の、最初の曜日
        var nextWeekStart = weekStart.AddDays(checked(7 * interval));
        for (var i = 0; i < 7; i++)
        {
            var date = nextWeekStart.AddDays(i);
            if (days.Contains(date.DayOfWeek))
            {
                return date;
            }
        }

        throw new InvalidOperationException("曜日が 1 つも指定されていません。");
    }

    private static DateOnly StartOfWeek(DateOnly date)
    {
        var diff = ((int)date.DayOfWeek - (int)FirstDayOfWeek + 7) % 7;
        return date.AddDays(-diff);
    }
}
