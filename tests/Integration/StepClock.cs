using System.Threading.Channels;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Moves time forward one timer at a time, so waits of any length finish immediately.</summary>
internal sealed class StepClock(DateTimeOffset start) : TimeProvider
{
    private readonly Channel<Pending> timers = Channel.CreateUnbounded<Pending>();
    private long ticks = start.UtcTicks;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Pending(callback, state, dueTime);
        timers.Writer.TryWrite(timer);
        return timer;
    }

    /// <summary>Waits for the next timer, advances to its due time, fires it and returns its length.</summary>
    public async Task<TimeSpan> StepAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var timer = await timers.Reader.ReadAsync(limit.Token);
        Interlocked.Add(ref ticks, timer.Due.Ticks);
        timer.Fire();
        return timer.Due;
    }

    private sealed class Pending(TimerCallback callback, object? state, TimeSpan due) : ITimer
    {
        public TimeSpan Due => due;
        public void Fire() => callback(state);
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
