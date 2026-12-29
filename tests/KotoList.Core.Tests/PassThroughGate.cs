using KotoList.Core.Abstractions;

namespace KotoList.Core.Tests;

/// <summary>待たずにそのまま行う <see cref="ILocalChangeGate"/>。行っている間かどうかと、回数を覚える。</summary>
internal sealed class PassThroughGate : ILocalChangeGate
{
    public bool IsInside { get; private set; }

    public int Count { get; private set; }

    public async Task<T> RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken ct = default)
    {
        IsInside = true;
        Count++;
        try
        {
            return await action();
        }
        finally
        {
            IsInside = false;
        }
    }
}
