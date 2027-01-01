using KotoList.Core.Domain;
using KotoList.Core.Models;

namespace KotoList.Core.Tests.Domain;

public class RecurrenceCalculatorTests
{
    [Theory]
    [InlineData(1, "2026-12-11")]
    [InlineData(3, "2026-12-13")]
    [InlineData(0, "2026-12-11")] // 1 未満は 1 として扱う
    public void 毎日(int interval, string expected)
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Daily, interval);

        RecurrenceCalculator.GetNextDate(rule, new DateOnly(2026, 12, 10)).ShouldBe(DateOnly.Parse(expected));
    }

    [Fact]
    public void 毎週_曜日指定なしなら7日後()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Weekly);

        RecurrenceCalculator.GetNextDate(rule, new DateOnly(2026, 12, 10)).ShouldBe(new DateOnly(2026, 12, 17));
    }

    [Fact]
    public void 毎週_同じ週の後の曜日があればその日()
    {
        // 2026-12-10 は木曜日。月・水・金 → 次は金曜日 12/11
        var rule = new RecurrenceRule(RecurrenceFrequency.Weekly, 1, DaysOfWeek.Monday | DaysOfWeek.Wednesday | DaysOfWeek.Friday);

        RecurrenceCalculator.GetNextDate(rule, new DateOnly(2026, 12, 10)).ShouldBe(new DateOnly(2026, 12, 11));
    }

    [Fact]
    public void 毎週_同じ週に無ければ次の週の最初の曜日()
    {
        // 2026-12-11（金）の次。月・水・金 → 翌週の月曜日 12/14
        var rule = new RecurrenceRule(RecurrenceFrequency.Weekly, 1, DaysOfWeek.Monday | DaysOfWeek.Wednesday | DaysOfWeek.Friday);

        RecurrenceCalculator.GetNextDate(rule, new DateOnly(2026, 12, 11)).ShouldBe(new DateOnly(2026, 12, 14));
    }

    [Fact]
    public void 隔週_次の対象の週は2週後()
    {
        // 2026-12-11（金）の次。隔週の月曜日 → 2 週後の週（12/20 始まり）の月曜日 12/21
        var rule = new RecurrenceRule(RecurrenceFrequency.Weekly, 2, DaysOfWeek.Monday);

        RecurrenceCalculator.GetNextDate(rule, new DateOnly(2026, 12, 11)).ShouldBe(new DateOnly(2026, 12, 21));
    }

    [Fact]
    public void 毎月_月末を超える日はその月の末日()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Monthly);

        RecurrenceCalculator.GetNextDate(rule, new DateOnly(2027, 1, 31)).ShouldBe(new DateOnly(2027, 2, 28));
    }

    [Fact]
    public void 毎年_うるう日の翌年は2月28日()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Yearly);

        RecurrenceCalculator.GetNextDate(rule, new DateOnly(2028, 2, 29)).ShouldBe(new DateOnly(2029, 2, 28));
    }

    [Theory]
    [InlineData(RecurrenceFrequency.Daily, 1, DaysOfWeek.None)]
    [InlineData(RecurrenceFrequency.Weekly, 1, DaysOfWeek.None)]
    [InlineData(RecurrenceFrequency.Weekly, 1, DaysOfWeek.Monday)]
    [InlineData(RecurrenceFrequency.Weekly, int.MaxValue, DaysOfWeek.Monday)]
    [InlineData(RecurrenceFrequency.Monthly, 1, DaysOfWeek.None)]
    [InlineData(RecurrenceFrequency.Yearly, 1, DaysOfWeek.None)]
    public void TryGetNextDate_日付の範囲を越えるならnull(RecurrenceFrequency frequency, int interval, DaysOfWeek days)
    {
        RecurrenceCalculator.TryGetNextDate(new RecurrenceRule(frequency, interval, days), DateOnly.MaxValue).ShouldBeNull();
    }

    [Fact]
    public void TryGetNextDate_範囲の中ならGetNextDateと同じ()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Monthly);

        RecurrenceCalculator.TryGetNextDate(rule, new DateOnly(2027, 1, 31)).ShouldBe(new DateOnly(2027, 2, 28));
    }
}
