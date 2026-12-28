using System.Diagnostics;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>At most four active requests per host and at least 25 ms between starts.</summary>
internal sealed class HttpRequestLimiter : IDisposable
{
    private readonly SemaphoreSlim active = new(4);
    private readonly SemaphoreSlim start = new(1);
    private long last;

    internal async Task<T> SendAsync<T>(Func<Task<T>> send, CancellationToken ct)
    {
        await active.WaitAsync(ct);
        try
        {
            await start.WaitAsync(ct);
            try
            {
                var delay = TimeSpan.FromMilliseconds(25) - Stopwatch.GetElapsedTime(last);
                if (delay > TimeSpan.Zero) await Task.Delay(delay, ct);
                last = Stopwatch.GetTimestamp();
            }
            finally { start.Release(); }
            return await send();
        }
        finally { active.Release(); }
    }

    public void Dispose() { active.Dispose(); start.Dispose(); }
}
