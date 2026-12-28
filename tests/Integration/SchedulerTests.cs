using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Drives the scheduler loop through simulated time.</summary>
public sealed class SchedulerTests
{
    private readonly StepClock clock = new(new(2026, 1, 1, 4, 0, 0, TimeSpan.Zero));
    private readonly SeoGeoAuditOptions settings = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<DateTime> starts = new();
    private readonly SemaphoreSlim started = new(0);

    private AuditScheduler Scheduler()
    {
        var service = Substitute.For<ISeoGeoAuditService>();
        service.RunAsync(default!, default).ReturnsForAnyArgs(_ =>
        {
            starts.Enqueue(clock.GetUtcNow().UtcDateTime);
            started.Release();
            return new AuditRun();
        });
        var name = Guid.NewGuid().ToString();
        var services = new ServiceCollection().AddSingleton(service)
            .AddDbContext<AuditDbContext>(o => o.UseInMemoryDatabase(name)).BuildServiceProvider();
        var options = Substitute.For<IOptionsMonitor<SeoGeoAuditOptions>>();
        options.CurrentValue.Returns(_ => new SeoGeoAuditOptions
        {
            Enabled = settings.Enabled,
            Schedule = new() { Enabled = settings.Schedule.Enabled, Cron = settings.Schedule.Cron }
        });
        return new AuditScheduler(services.GetRequiredService<IServiceScopeFactory>(), options,
            NullLogger<AuditScheduler>.Instance, clock);
    }

    private async Task AdvanceToAsync(DateTime time)
    {
        while (clock.GetUtcNow().UtcDateTime < time)
            Assert.InRange(await clock.StepAsync(), TimeSpan.Zero, TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task QuarterlyScheduleRunsOnTimeInWaitsOfAtMostAnHour()
    {
        settings.Schedule.Cron = "30 3 1 */3 *";
        using var scheduler = Scheduler();
        await scheduler.StartAsync(default);
        foreach (var expected in new[] { new DateTime(2026, 4, 1, 3, 30, 0), new DateTime(2026, 7, 1, 3, 30, 0) })
        {
            await AdvanceToAsync(expected);
            Assert.True(await started.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.True(starts.TryDequeue(out var actual));
            Assert.Equal(expected, actual);
        }
        Assert.False(scheduler.LastTickFailed);
        await scheduler.StopAsync(default);
        Assert.Empty(starts);
    }

    [Fact]
    public async Task ChangedCronIsPickedUpWithinAnHour()
    {
        settings.Schedule.Cron = "0 3 1 */3 *";
        using var scheduler = Scheduler();
        await scheduler.StartAsync(default);
        await AdvanceToAsync(new DateTime(2026, 1, 1, 10, 0, 0));
        settings.Schedule.Cron = "15 12 * * *";
        await AdvanceToAsync(new DateTime(2026, 1, 1, 12, 15, 0));
        Assert.True(await started.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(new DateTime(2026, 1, 1, 12, 15, 0), Assert.Single(starts));
        await scheduler.StopAsync(default);
    }

    [Fact]
    public async Task ScheduleDisabledDuringTheWaitDoesNotRun()
    {
        settings.Schedule.Cron = "0 6 * * *";
        using var scheduler = Scheduler();
        await scheduler.StartAsync(default);
        await clock.StepAsync();
        settings.Schedule.Enabled = false;
        await AdvanceToAsync(new DateTime(2026, 1, 1, 8, 0, 0));
        await scheduler.StopAsync(default);
        Assert.Empty(starts);
    }
}
