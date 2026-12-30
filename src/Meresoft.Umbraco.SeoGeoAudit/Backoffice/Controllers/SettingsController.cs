using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Security;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Backoffice endpoints for settings.</summary>
[Route("umbraco/management/api/v1/seogeoaudit/settings")]
public sealed class SettingsController(IOptionsMonitor<SeoGeoAuditOptions> options,
    IValidateOptions<SeoGeoAuditOptions> validator, SettingsOverrides overrides, AuditDbContext db,
    IBackOfficeSecurityAccessor security, DistributedCache servers, ILogger<SettingsController> logger) : AuditControllerBase
{
    [HttpGet]
    [Authorize(Policy = SeoGeoAuditPermissions.Settings)]
    public IActionResult Get()
    {
        var settings = Sanitized();
        return Ok(new
        {
            CanManageSearchConsole = User.IsInRole("admin"),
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
        integrations.GoogleBusinessProfile.ClientSecret = "";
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
        // Unreadable settings cannot be compared, and saving replaces any provider credentials they hold.
        if ((overrides.Unreadable || JsonSerializer.Serialize(Sanitized().Integrations) != JsonSerializer.Serialize(next))
            && !(await authorization.AuthorizeAsync(User, HttpContext, SeoGeoAuditPermissions.Integrations)).Succeeded)
            return Forbid();
        if (!User.IsInRole("admin") && (overrides.Unreadable ||
            JsonSerializer.Serialize(Sanitized().Integrations.GoogleSearchConsole) != JsonSerializer.Serialize(next.GoogleSearchConsole)))
            return Forbid();
        if (string.IsNullOrEmpty(next.GoogleSearchConsole.ClientSecret))
            next.GoogleSearchConsole.ClientSecret = current.GoogleSearchConsole.ClientSecret;
        if (string.IsNullOrEmpty(next.PageSpeedInsights.ApiKey))
            next.PageSpeedInsights.ApiKey = current.PageSpeedInsights.ApiKey;
        if (string.IsNullOrEmpty(next.GoogleBusinessProfile.ClientSecret))
            next.GoogleBusinessProfile.ClientSecret = current.GoogleBusinessProfile.ClientSecret;

        await overrides.SaveAsync(db, input, user.Id, ct);
        servers.RefreshAll(Configuration.SettingsCacheRefresher.Id);
        logger.LogInformation("SEO/GEO settings updated by backoffice user {UserId}", user.Id);
        return NoContent();
    }
}

/// <summary>Persists protected runtime options and refreshes the options monitor after writes.</summary>
public sealed class SettingsOverrides(IDataProtectionProvider protection,
    IOptionsMonitorCache<SeoGeoAuditOptions> cache, ILogger<SettingsOverrides> logger) : IPostConfigureOptions<SeoGeoAuditOptions>
{
    private const string Key = "SeoGeoAudit.RuntimeOptions";
    private readonly IDataProtector _protector = protection.CreateProtector(Key);
    private volatile string? _snapshot;

    /// <summary>The stored settings exist but could not be decrypted. Scheduled audits stay off until they are saved again.</summary>
    internal volatile bool Unreadable;

    public void PostConfigure(string? name, SeoGeoAuditOptions options)
    {
        if (Unreadable) options.Schedule.Enabled = false;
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
        try
        {
            var saved = JsonSerializer.Deserialize<SeoGeoAuditOptions>(_protector.Unprotect(JsonSerializer.Deserialize<string>(row.ValueJson)!))!;
            var corrected = Configuration.SeoGeoAuditOptionsValidator.Correct(saved);
            if (corrected.Count > 0)
                logger.LogWarning("Saved SEO/GEO settings outside the supported bounds were corrected: {Settings}. Review and save them in Settings",
                    string.Join(", ", corrected));
            _snapshot = JsonSerializer.Serialize(saved);
            Unreadable = false;
        }
        catch (CryptographicException ex)
        {
            // Keep the stored row: it becomes readable again once the original key ring is back.
            Unreadable = true;
            logger.LogError(ex, "Saved SEO/GEO settings could not be decrypted. Application configuration is in use and scheduled audits " +
                "are off. Restore the Data Protection keys and restart, or save the settings again");
        }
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
        Unreadable = false;
        cache.TryRemove(Options.DefaultName);
    }
}

/// <summary>Loads overrides after audit migrations have run.</summary>
public sealed class SettingsStartup(IServiceScopeFactory factory, AuditDatabase database)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (!database.Ready) return;
        await using var scope = factory.CreateAsyncScope();
        await Configuration.SettingsCacheRefresher.LoadAsync(scope.ServiceProvider, cancellationToken);
    }
}
