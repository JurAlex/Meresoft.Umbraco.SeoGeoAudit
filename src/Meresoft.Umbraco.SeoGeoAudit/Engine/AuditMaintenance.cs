using System.Collections.Concurrent;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Tracks executions owned by this process until the owning scope finishes.</summary>
public sealed class RunActivity
{
    internal readonly ConcurrentDictionary<Guid, byte> Active = new();
    internal static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);
}

/// <summary>Finalizes abandoned runs without repeating checks, external calls or edits.</summary>
public sealed class AuditRecoveryService(AuditDbContext db, TimeProvider clock)
{
    public Task<int> RecoverAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var cutoff = now - RunActivity.Timeout;
        return db.AuditRuns.Where(r => r.Status == AuditRunStatus.Running &&
            (EF.Property<DateTime?>(r, "LastActivityUtc") ?? r.StartedAtUtc) <= cutoff)
            .ExecuteUpdateAsync(update => update
                .SetProperty(r => r.Status, AuditRunStatus.Failed)
                .SetProperty(r => r.FinishedAtUtc, now)
                .SetProperty(r => r.ErrorMessage, "Audit interrupted: activity heartbeat expired."), ct);
    }
}

internal sealed class AuditMaintenance(IServiceScopeFactory factory, RunActivity activity, AuditDatabase database, TimeProvider clock,
    ILogger<AuditMaintenance> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken ct) =>
        Task.WhenAll(LoopAsync(true, ct), LoopAsync(false, ct));

    private async Task LoopAsync(bool heartbeat, CancellationToken ct)
    {
        var cleanupAt = DateTimeOffset.MinValue;
        while (!ct.IsCancellationRequested)
        {
            if (!database.Ready)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), clock, ct);
                continue;
            }
            try
            {
                await using var scope = factory.CreateAsyncScope();
                var sp = scope.ServiceProvider;
                if (heartbeat)
                {
                    var ids = activity.Active.Keys.ToArray();
                    var now = clock.GetUtcNow().UtcDateTime;
                    if (ids.Length > 0)
                        await sp.GetRequiredService<AuditDbContext>().AuditRuns
                            .Where(r => r.Status == AuditRunStatus.Running && ids.Contains(r.Id))
                            .ExecuteUpdateAsync(update => update.SetProperty(r => EF.Property<DateTime?>(r, "LastActivityUtc"), now), ct);
                }
                else
                {
                    await sp.GetRequiredService<AuditRecoveryService>().RecoverAsync(ct);
                    if (clock.GetUtcNow() >= cleanupAt)
                    {
                        await sp.GetRequiredService<AuditRetentionService>().CleanAsync(ct);
                        cleanupAt = clock.GetUtcNow().AddHours(24);
                    }
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Audit maintenance failed");
            }
            await Task.Delay(TimeSpan.FromMinutes(1), clock, ct);
        }
    }
}
