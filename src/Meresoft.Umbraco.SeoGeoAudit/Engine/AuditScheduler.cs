using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NCrontab;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Starts full audits on a UTC cron schedule.</summary>
public sealed class AuditScheduler(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<SeoGeoAuditOptions> options,
    ILogger<AuditScheduler> logger, AuditDatabase database, TimeProvider clock) : BackgroundService
{
    /// <summary>Executes one scheduled full audit in an independent service scope.</summary>
    public async Task<AuditRun> RunOnceAsync(CancellationToken ct) =>
        await TickAsync(clock.GetUtcNow().UtcDateTime, ct) ?? throw new InvalidOperationException("Schedule lease unavailable.");

    internal volatile bool LastTickFailed;

    private async Task<AuditRun?> TickAsync(DateTime occurrence, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<ISeoGeoAuditService>();
        var request = new AuditOptions { Full = true, Trigger = AuditTrigger.Scheduled };
        var store = sp.GetRequiredService<ILeaseStore>();
        var owner = Guid.NewGuid();
        if (!await store.AcquireAsync(owner, occurrence, ct)) return null;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var watchdog = new CancellationTokenSource(LeaseStore.Duration, clock);
        using var run = CancellationTokenSource.CreateLinkedTokenSource(ct, watchdog.Token);
        var renewal = RenewAsync();
        try
        {
            return await service.RunAsync(request, run.Token);
        }
        finally
        {
            await lifetime.CancelAsync();
            await renewal;
            await store.ReleaseAsync(owner, CancellationToken.None);
        }

        async Task RenewAsync()
        {
            try
            {
                while (true)
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), clock, lifetime.Token);
                    if (!await store.RenewAsync(owner, lifetime.Token)) break;
                    watchdog.CancelAfter(LeaseStore.Duration);
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError(ex, "Lease renewal failed"); }
            await run.CancelAsync();
        }
    }

    // Task.Delay cannot exceed about 49 days, and a single long wait would miss changed settings.
    private static readonly TimeSpan MaxWait = TimeSpan.FromHours(1);

    /// <summary>Waits for the occurrence, or returns false as soon as the schedule it belongs to is no longer current.</summary>
    private async Task<bool> WaitAsync(DateTime occurrence, string cron, CancellationToken ct)
    {
        while (true)
        {
            var current = options.CurrentValue;
            if (!current.Enabled || !current.Schedule.Enabled || current.Schedule.Cron != cron) return false;
            var delay = occurrence - clock.GetUtcNow().UtcDateTime;
            if (delay <= TimeSpan.Zero) return true;
            await Task.Delay(delay < MaxWait ? delay : MaxWait, clock, ct);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!database.Ready)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), clock, stoppingToken);
                    continue;
                }

                var seo = options.CurrentValue;
                if (!seo.Enabled || !seo.Schedule.Enabled)
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), clock, stoppingToken);
                    continue;
                }

                var next = CrontabSchedule.Parse(seo.Schedule.Cron).GetNextOccurrence(clock.GetUtcNow().UtcDateTime);
                if (!await WaitAsync(next, seo.Schedule.Cron, stoppingToken)) continue;
                await TickAsync(next, stoppingToken);
                LastTickFailed = false;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LastTickFailed = true;
                logger.LogError(ex, "Scheduled audit failed");
                await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
            }
        }
    }
}
