using KotoList.Core.Abstractions;

namespace KotoList.Core.Tests;

/// <summary>時刻を固定する <see cref="IClock"/>（設計書 12 章）。</summary>
internal sealed class TestClock(DateTimeOffset utcNow, DateOnly today) : IClock
{
    public TestClock()
        : this(new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero), new DateOnly(2026, 12, 10))
    {
    }

    public DateTimeOffset UtcNow { get; set; } = utcNow;

    public DateOnly Today { get; set; } = today;
}
