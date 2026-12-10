using KotoList.Core.Abstractions;

namespace KotoList.Core.Services;

/// <summary>実際の時刻を返す <see cref="IClock"/>。</summary>
public sealed class SystemClock(TimeProvider timeProvider) : IClock
{
    public SystemClock()
        : this(TimeProvider.System)
    {
    }

    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
}
