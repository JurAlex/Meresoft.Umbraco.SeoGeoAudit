using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Assigns audit profiles to document types. Manages user-defined page rules.</summary>
[ApiController, Authorize(Policy = "BackOfficeAccess"), Authorize(Policy = SeoGeoAuditPermissions.Settings)]
[Route("umbraco/management/api/v1/seogeoaudit/settings/profiles")]
public sealed class ProfilesController(AuditDbContext db, DocumentProfiles profiles, IOptions<ProfileOptions> file,
    IContentTypeService documents, IBackOfficeSecurityAccessor security) : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new
    {
        types = documents.GetAll().Select(t => t.Alias).Distinct().Order(),
        profiles = profiles.Current.All.Select(p => new { p.Name, exclude = p.Exclude.Order(StringComparer.Ordinal), p.Thresholds,
            p.Severities, revision = profiles.Revisions.TryGetValue(p.Name, out var revision) ? (Guid?)revision : null }),
        rules = HttpContext.RequestServices.GetRequiredService<IAuditCheckRegistry>().GetAll()
            .Where(c => CheckScopes.IsPage(c.Id)).Select(c => new { c.Id, severity = c.Severity.ToString() }),
        limits = AuditRunner.BuildThresholds(HttpContext.RequestServices.GetRequiredService<IOptions<Abstractions.Models.Configuration.SeoGeoAuditOptions>>().Value),
        file = file.Value.DocumentTypes, saved = profiles.Saved
    });

    [HttpPut]
    public async Task<IActionResult> Put(string type, string? profile, CancellationToken ct)
    {
        await profiles.Writer.WaitAsync(ct);
        try { return await AssignAsync(type, profile, ct); }
        finally { profiles.Writer.Release(); }
    }

    private async Task<IActionResult> AssignAsync(string type, string? profile, CancellationToken ct)
    {
        if (security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        if (documents.GetAll().FirstOrDefault(t => t.Alias.Equals(type, StringComparison.OrdinalIgnoreCase)) is not { } document)
            return BadRequest($"Unknown document type '{type}'.");
        if (!string.IsNullOrEmpty(profile) && !profiles.Current.Contains(profile)) return BadRequest($"Unknown profile '{profile}'.");
        var key = DocumentProfiles.Key + "." + document.Alias;
        var row = await db.AuditSettings.SingleOrDefaultAsync(s => s.Key == key && s.SiteId == null && s.Culture == null, ct);
        if (string.IsNullOrEmpty(profile))
        {
            if (row != null) db.Remove(row);
        }
        else
        {
            if (row == null) db.Add(row = new AuditSetting { Id = Guid.NewGuid(), Key = key, ValueJson = "" });
            row.ValueJson = JsonSerializer.Serialize(profiles.Current.Named(profile).Name);
            row.UpdatedAtUtc = DateTime.UtcNow;
            row.UpdatedByUserId = user.Id;
        }
        await db.SaveChangesAsync(ct);
        await profiles.LoadAsync(db, ct);
        return NoContent();
    }

    /// <summary>Creates a custom profile or replaces the specified revision.</summary>
    [HttpPut("definitions/{name}")]
    [RequestSizeLimit(65536)]
    public Task<IActionResult> Save(string name, [FromBody] ProfileDefinition definition,
        [FromQuery] Guid? revision, CancellationToken ct) => WriteAsync(name, definition, revision, ct);

    /// <summary>Removes an unassigned user-defined profile.</summary>
    [HttpDelete("definitions/{name}")]
    public Task<IActionResult> Delete(string name, [FromQuery] Guid revision, CancellationToken ct) =>
        WriteAsync(name, null, revision, ct);

    private async Task<IActionResult> WriteAsync(string name, ProfileDefinition? definition, Guid? revision, CancellationToken ct)
    {
        if (security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        if (name.Length is < 1 or > ProfileSet.MaxNameLength || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            return BadRequest("Use 1 to 50 letters, digits, hyphens or underscores.");
        if (new ProfileSet(file.Value).Contains(name)) return Conflict("Copy a supplied profile before editing it.");
        if (definition != null)
        {
            if (definition.Thresholds == null || definition.Severities == null || definition.Exclude?.Any(string.IsNullOrWhiteSpace) == true ||
                definition.Severities.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != definition.Severities.Count ||
                definition.Thresholds.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != definition.Thresholds.Count)
                return BadRequest("Invalid page rule or threshold.");
            var validation = HttpContext.RequestServices.GetRequiredService<IValidateOptions<ProfileOptions>>()
                .Validate(null, new ProfileOptions { Definitions = { [name] = definition } });
            if (validation.Failed) return BadRequest(validation.FailureMessage);
        }
        await profiles.Writer.WaitAsync(ct);
        try
        {
            var key = DocumentProfiles.Prefix + name.ToLowerInvariant();
            var row = await db.AuditSettings.SingleOrDefaultAsync(s => s.Key == key && s.SiteId == null && s.Culture == null, ct);
            if (row?.Id != revision) return Conflict("The profile changed. Reload Settings.");
            if (definition == null && profiles.Saved.Values.Contains(name, StringComparer.OrdinalIgnoreCase))
                return Conflict("Remove document type assignments first.");
            if (row != null) db.Remove(row);
            if (definition != null)
                db.Add(new AuditSetting { Id = Guid.NewGuid(), Key = key, ValueJson = JsonSerializer.Serialize(definition),
                    UpdatedAtUtc = DateTime.UtcNow, UpdatedByUserId = user.Id });
            await db.SaveChangesAsync(ct);
            await profiles.LoadAsync(db, ct);
            return Get();
        }
        catch (DbUpdateException) { return Conflict("The profile changed. Reload Settings."); }
        finally { profiles.Writer.Release(); }
    }
}
