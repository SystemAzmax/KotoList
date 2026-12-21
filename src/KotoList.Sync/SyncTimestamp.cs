using System.Globalization;
using System.Text.RegularExpressions;

namespace KotoList.Sync;

/// <summary>
/// 同期の形式の日時と日付の読み書き（同期の形式 2.7、2.8）。かんたんルーレットの <c>SyncTimestamp</c> を元にした。
/// 日時は UTC でミリ秒まで書く（<c>yyyy-MM-ddTHH:mm:ss.fffZ</c>）。読むときは、小数の秒が 3 桁より多くても、
/// 無くても、時差が付いていても読み、ミリ秒より細かい値は切り捨てる。日付は <c>yyyy-MM-dd</c>。
/// </summary>
public static partial class SyncTimestamp
{
    /// <summary>書くときの日時の書式。</summary>
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    /// <summary>日付の書式。</summary>
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>小数の秒のうち、使う桁数（ミリ秒まで）。</summary>
    private const int FractionDigits = 3;

    /// <summary>日時の文字列を読む。読めた日時は UTC で、ミリ秒まで。</summary>
    public static bool TryParse(string? text, out DateTimeOffset value)
    {
        value = default;
        if (text is null)
        {
            return false;
        }

        var match = TimePattern().Match(text.Trim());
        if (!match.Success)
        {
            return false;
        }

        try
        {
            var time = new DateTimeOffset(
                Number(match, 1), Number(match, 2), Number(match, 3),
                Number(match, 4), Number(match, 5), Number(match, 6),
                TimeSpan.Zero);

            var zone = match.Groups[8].Value;
            if (zone != "Z")
            {
                var offset = new TimeSpan(
                    int.Parse(zone.AsSpan(1, 2), CultureInfo.InvariantCulture),
                    int.Parse(zone.AsSpan(4, 2), CultureInfo.InvariantCulture),
                    0);
                time = zone[0] == '+' ? time - offset : time + offset;
            }

            var fraction = match.Groups[7].Value;
            if (fraction.Length > 0)
            {
                var millis = (fraction + "00")[..FractionDigits];
                time = time.AddMilliseconds(int.Parse(millis, CultureInfo.InvariantCulture));
            }

            value = time;
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            // 13 月や 60 秒など、日時として正しくない値
            return false;
        }
    }

    /// <summary>日時を同期の形式の文字列にする（UTC、ミリ秒まで）。</summary>
    public static string Format(DateTimeOffset value) =>
        Truncate(value).UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>日時のミリ秒より細かい値を切り捨て、UTC にする（比べるときはこの値で比べる）。</summary>
    public static DateTimeOffset Truncate(DateTimeOffset value) =>
        DateTimeOffset.FromUnixTimeMilliseconds(value.ToUnixTimeMilliseconds());

    /// <summary>日付の文字列（<c>yyyy-MM-dd</c>）を読む。</summary>
    public static bool TryParseDate(string? text, out DateOnly value) =>
        DateOnly.TryParseExact(text?.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    /// <summary>日付を同期の形式の文字列（<c>yyyy-MM-dd</c>）にする。</summary>
    public static string FormatDate(DateOnly value) =>
        value.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static int Number(Match match, int group) =>
        int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(
        "^([0-9]{4})-([0-9]{2})-([0-9]{2})T([0-9]{2}):([0-9]{2}):([0-9]{2})(?:\\.([0-9]+))?(Z|[+-][0-9]{2}:[0-9]{2})$",
        RegexOptions.CultureInvariant)]
    private static partial Regex TimePattern();
}
