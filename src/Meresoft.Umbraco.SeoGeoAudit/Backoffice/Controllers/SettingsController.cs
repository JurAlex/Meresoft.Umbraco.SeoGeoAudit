using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Security;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Backoffice endpoints for settings.</summary>
[ApiController]
[Authorize(Policy = "BackOfficeAccess")]
[Route("umbraco/management/api/v1/seogeoaudit/settings")]
public sealed class SettingsController(IOptionsMonitor<SeoGeoAuditOptions> options,
    IValidateOptions<SeoGeoAuditOptions> validator, SettingsOverrides overrides, AuditDbContext db,
    IBackOfficeSecurityAccessor security, ILogger<SettingsController> logger) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = SeoGeoAuditPermissions.Settings)]
    public IActionResult Get()
    {
        var settings = Sanitized();
        return Ok(new
        {
            settings.Enabled, settings.Schedule, settings.Engine, settings.Scope,
            Storage = new { settings.Storage.RetentionMonths }, Integrations = new { settings.Integrations.GoogleSearchConsole, settings.Integrations.PageSpeedInsights, settings.Integrations.GoogleBusinessProfile }, settings.Thresholds
        });
    }

    private SeoGeoAuditOptions Sanitized()
    {
        var copy = JsonSerializer.Deserialize<SeoGeoAuditOptions>(JsonSerializer.Serialize(options.CurrentValue))!;
        var integrations = copy.Integrations;
        integrations.GoogleSearchConsole.ClientSecret = "";
        integrations.PageSpeedInsights.ApiKey = "";
        integrations.AiVisibility = new();
        return copy;
    }

    [HttpPut]
    [Authorize(Policy = SeoGeoAuditPermissions.Settings)]
    public async Task<IActionResult> Put(SeoGeoAuditOptions input, CancellationToken ct,
        [FromServices] IAuthorizationService authorization)
    {
        if (security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        // Older installations retain their existing audit log retention period.
        if (input.Storage != null) input.Storage.FixRollbackDays = options.CurrentValue.Storage.FixRollbackDays;
        var validation = validator.Validate(Options.DefaultName, input);
        if (validation.Failed) return BadRequest(validation.Failures);

        var current = options.CurrentValue.Integrations;
        var next = input.Integrations;
        next.AiVisibility = new();
        if (JsonSerializer.Serialize(Sanitized().Integrations) != JsonSerializer.Serialize(next)
            && !(await authorization.AuthorizeAsync(User, HttpContext, SeoGeoAuditPermissions.Integrations)).Succeeded)
            return Forbid();
        if (string.IsNullOrEmpty(next.GoogleSearchConsole.ClientSecret))
            next.GoogleSearchConsole.ClientSecret = current.GoogleSearchConsole.ClientSecret;
        if (string.IsNullOrEmpty(next.PageSpeedInsights.ApiKey))
            next.PageSpeedInsights.ApiKey = current.PageSpeedInsights.ApiKey;

        await overrides.SaveAsync(db, input, user.Id, ct);
        logger.LogInformation("SEO/GEO settings updated by backoffice user {UserId}", user.Id);
        return NoContent();
    }
}

/// <summary>Persists protected runtime options and refreshes the options monitor after writes.</summary>
public sealed class SettingsOverrides(IDataProtectionProvider protection,
    IOptionsMonitorCache<SeoGeoAuditOptions> cache) : IPostConfigureOptions<SeoGeoAuditOptions>
{
    private const string Key = "SeoGeoAudit.RuntimeOptions";
    private readonly IDataProtector _protector = protection.CreateProtector(Key);
    private volatile string? _snapshot;

    public void PostConfigure(string? name, SeoGeoAuditOptions options)
    {
        if (_snapshot is not { } json) return;
        var saved = JsonSerializer.Deserialize<SeoGeoAuditOptions>(json)!;
        options.Enabled = saved.Enabled;
        options.Schedule = saved.Schedule;
        options.Engine = saved.Engine;
        options.Scope = saved.Scope;
        options.Storage = saved.Storage;
        options.Integrations = saved.Integrations;
        options.Thresholds = saved.Thresholds;
    }

    private static Task<AuditSetting?> FindAsync(AuditDbContext db, CancellationToken ct) =>
        db.AuditSettings.SingleOrDefaultAsync(s => s.Key == Key && s.SiteId == null && s.Culture == null, ct);

    internal async Task LoadAsync(AuditDbContext db, CancellationToken ct)
    {
        if (await FindAsync(db, ct) is not { } row) return;
        _snapshot = _protector.Unprotect(JsonSerializer.Deserialize<string>(row.ValueJson)!);
        cache.TryRemove(Options.DefaultName);
    }

    internal async Task SaveAsync(AuditDbContext db, SeoGeoAuditOptions input, int userId, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(input);
        var row = await FindAsync(db, ct);
        if (row is null)
        {
            row = new AuditSetting { Id = Guid.NewGuid(), Key = Key, ValueJson = "" };
            db.AuditSettings.Add(row);
        }
        row.ValueJson = JsonSerializer.Serialize(_protector.Protect(json));
        row.UpdatedAtUtc = DateTime.UtcNow;
        row.UpdatedByUserId = userId;
        await db.SaveChangesAsync(ct);
        _snapshot = json;
        cache.TryRemove(Options.DefaultName);
    }
}

/// <summary>Loads overrides after audit migrations have run.</summary>
public sealed class SettingsStartup(IServiceScopeFactory factory, SettingsOverrides settings, IRuntimeState runtime)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtime.Level != RuntimeLevel.Run) return;
        await using var scope = factory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        await settings.LoadAsync(db, cancellationToken);
        await scope.ServiceProvider.GetRequiredService<FieldOverrides>().LoadAsync(db, cancellationToken);
    }
}
