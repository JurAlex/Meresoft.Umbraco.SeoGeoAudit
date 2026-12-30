using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Diagnostics;

/// <summary>Read-only checks of plugin dependencies and recent activity.</summary>
public sealed class AuditHealthCheck(IServiceProvider services, TimeProvider clock) : IHealthCheck
{
    /// <summary>Registers the plugin diagnostics and, unless disabled, the check in the host's shared health report.</summary>
    internal static void Register(IServiceCollection services, IConfiguration config)
    {
        services.AddScoped<AuditHealthCheck>();
        if (config.GetValue("Meresoft:SeoGeoAudit:HealthCheck:Enabled", true))
            services.AddHealthChecks().AddCheck<AuditHealthCheck>("Meresoft.SeoGeoAudit", tags: ["seogeoaudit"]);
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;
        ct.ThrowIfCancellationRequested();
        var data = new Dictionary<string, object>();
        if (!services.GetRequiredService<AuditDatabase>().Supported)
            return new HealthCheckResult(HealthStatus.Degraded, data: new Dictionary<string, object>
            {
                ["database"] = "Unsupported", ["databaseReason"] = AuditDatabase.UnsupportedReason, ["scheduler"] = "Disabled"
            });
        var status = HealthStatus.Healthy;
        try
        {
            var settings = services.GetRequiredService<IOptions<SeoGeoAuditOptions>>().Value;
            if (new SeoGeoAuditOptionsValidator().Validate(null, settings).Failed)
                throw new InvalidOperationException();
            data["settings"] = "Valid";
            if (services.GetRequiredService<SettingsOverrides>().Unreadable)
            {
                data["settings"] = "Unreadable";
                data["settingsReason"] = "Saved settings could not be decrypted with the current Data Protection keys. " +
                    "Restore the keys and restart, or save the settings again.";
                status = HealthStatus.Degraded;
            }
            var scheduler = services.GetRequiredService<AuditScheduler>();
            var state = !settings.Enabled || !settings.Schedule.Enabled ? "Disabled"
                : scheduler.ExecuteTask is not { IsCompleted: false } ? "Stopped"
                : scheduler.LastTickFailed ? "Failed" : "Running";
            data["scheduler"] = state;
            if (state is "Stopped" or "Failed") status = HealthStatus.Degraded;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            data["settings"] = "Invalid";
            data["scheduler"] = "Unknown";
            status = HealthStatus.Unhealthy;
        }

        try
        {
            var registry = services.GetRequiredService<IAuditCheckRegistry>();
            var checks = registry.GetAll();
            var valid = checks.Count > 0 && checks.All(c => registry.GetById(c.Id) == c);
            data["registries"] = valid ? "Consistent" : "Inconsistent";
            if (!valid) status = HealthStatus.Unhealthy;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            data["registries"] = "Unavailable";
            status = HealthStatus.Unhealthy;
        }

        try
        {
            var db = services.GetRequiredService<AuditDbContext>();
            // Project the mapped columns but never read the contents of settings or audit payloads.
            async Task Probe<T>() where T : class =>
                await db.Set<T>().AsNoTracking().Where(_ => false).ToListAsync(ct);
            await Probe<AuditRun>();
            await Probe<AuditRunCheckResult>();
            await Probe<AuditSetting>();
            await Probe<AuditFixLog>();
            await Probe<AuditSnapshot>();
            await Probe<ResultScope>();
            await Probe<ScheduleLease>();
            await Probe<IgnoreRule>();
            var cutoff = clock.GetUtcNow().UtcDateTime - RunActivity.Timeout;
            var overdue = await db.AuditRuns.CountAsync(r => r.Status == AuditRunStatus.Running &&
                (EF.Property<DateTime?>(r, "LastActivityUtc") ?? r.StartedAtUtc) <= cutoff, ct);
            var last = await db.AuditRuns.Where(r => r.Status == AuditRunStatus.Completed)
                .MaxAsync(r => r.FinishedAtUtc, ct);
            data["database"] = "Ready";
            data["overdueRuns"] = overdue;
            data["lastSuccessUtc"] = last.HasValue ? DateTime.SpecifyKind(last.Value, DateTimeKind.Utc).ToString("O") : "Never";
            if (overdue > 0 && status == HealthStatus.Healthy) status = HealthStatus.Degraded;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            data["database"] = "Unavailable";
            status = HealthStatus.Unhealthy;
        }
        return new HealthCheckResult(status, data: data);
    }
}
