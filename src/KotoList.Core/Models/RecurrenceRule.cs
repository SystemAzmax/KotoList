namespace KotoList.Core.Models;

/// <summary>繰り返しの頻度。</summary>
public enum RecurrenceFrequency
{
    Daily = 0,
    Weekly = 1,
    Monthly = 2,
    Yearly = 3,
}

/// <summary>週単位で繰り返すときの曜日（複数指定できるフラグ）。</summary>
[Flags]
public enum DaysOfWeek
{
    None = 0,
    Sunday = 1 << 0,
    Monday = 1 << 1,
    Tuesday = 1 << 2,
    Wednesday = 1 << 3,
    Thursday = 1 << 4,
    Friday = 1 << 5,
    Saturday = 1 << 6,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekend = Saturday | Sunday,
}

/// <summary>
/// 繰り返しの規則（値オブジェクト。設計書 5.2）。
/// </summary>
/// <param name="Frequency">頻度。</param>
/// <param name="Interval">間隔。2 なら隔日・隔週など。1 未満は 1 として扱う。</param>
/// <param name="DaysOfWeek">週単位のときの曜日。None なら元の日と同じ曜日。</param>
public sealed record RecurrenceRule(
    RecurrenceFrequency Frequency,
    int Interval = 1,
    DaysOfWeek DaysOfWeek = DaysOfWeek.None);

/// <summary><see cref="DaysOfWeek"/> の補助。</summary>
public static class DaysOfWeekExtensions
{
    /// <summary><see cref="DayOfWeek"/> を、対応する <see cref="DaysOfWeek"/> のフラグにする。</summary>
    public static DaysOfWeek ToFlag(this DayOfWeek day) => (DaysOfWeek)(1 << (int)day);

    /// <summary>指定した曜日が含まれているか。</summary>
    public static bool Contains(this DaysOfWeek days, DayOfWeek day) => (days & day.ToFlag()) != 0;
}
