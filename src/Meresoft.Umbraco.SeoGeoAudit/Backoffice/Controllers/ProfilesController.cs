using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Assigns audit profiles to document types. Profiles themselves are defined in configuration.</summary>
[Authorize(Policy = SeoGeoAuditPermissions.Settings)]
[Route("umbraco/management/api/v1/seogeoaudit/settings/profiles")]
public sealed class ProfilesController(AuditDbContext db, DocumentProfiles profiles, IOptions<ProfileOptions> file,
    IContentTypeService documents, IBackOfficeSecurityAccessor security, DistributedCache servers) : AuditControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new
    {
        types = documents.GetAll().Select(t => t.Alias).Distinct().Order(),
        profiles = profiles.Current.All.Select(p => new { p.Name, exclude = p.Exclude.Order(StringComparer.Ordinal), p.Thresholds }),
        file = file.Value.DocumentTypes, saved = profiles.Saved
    });

    [HttpPut]
    public async Task<IActionResult> Put(string type, string? profile, CancellationToken ct)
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
        servers.RefreshAll(SettingsCacheRefresher.Id);
        return NoContent();
    }
}
