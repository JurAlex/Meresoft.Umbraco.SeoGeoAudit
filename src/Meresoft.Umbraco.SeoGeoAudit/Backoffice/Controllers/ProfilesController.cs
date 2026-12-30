using System.Globalization;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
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

/// <summary>Defines audit profiles and assigns them to document types.</summary>
[Authorize(Policy = SeoGeoAuditPermissions.Settings)]
[Route("umbraco/management/api/v1/seogeoaudit/settings/profiles")]
public sealed class ProfilesController(AuditDbContext db, DocumentProfiles profiles, IOptions<ProfileOptions> file,
    IValidateOptions<ProfileOptions> validator, IAuditCheckRegistry registry, IOptions<SeoGeoAuditOptions> options,
    IContentTypeService documents, IBackOfficeSecurityAccessor security, DistributedCache servers) : AuditControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new
    {
        types = documents.GetAll().Select(t => t.Alias).Distinct().Order(),
        profiles = profiles.Current.All.Select(p => new
        {
            p.Name, revision = profiles.Revisions.GetValueOrDefault(p.Name), exclude = p.Exclude.Order(StringComparer.Ordinal), p.Thresholds,
            severities = p.Severities.ToDictionary(s => s.Key, s => s.Value.ToString()),
            source = profiles.SavedDefinitions.Contains(p.Name) ? "Settings" : InFile(p.Name) ? "Configuration" : "Supplied",
            removable = !InFile(p.Name) && !ProfileSet.IsSupplied(p.Name)
        }),
        checks = registry.GetAll().Where(c => CheckScopes.IsPage(c.Id)).OrderBy(c => c.Id, StringComparer.Ordinal)
            .Select(c => new { c.Id, severity = c.Severity.ToString() }),
        thresholds = AuditRunner.BuildThresholds(options.Value).ToDictionary(t => t.Key, t => int.Parse(t.Value, CultureInfo.InvariantCulture)),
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
        else Store(row, key, JsonSerializer.Serialize(profiles.Current.Named(profile).Name), user.Id);
        return await ApplyAsync(ct);
    }

    /// <summary>A complete profile. It replaces the supplied one or the one from the file with the same name.</summary>
    public sealed record Definition(string[]? Exclude, Dictionary<string, int>? Thresholds, Dictionary<string, string>? Severities);

    [HttpPut("definitions/{name}")]
    public async Task<IActionResult> Define(string name, Definition input, CancellationToken ct, [FromQuery] Guid? revision = null)
    {
        if (security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        var definition = new ProfileDefinition { Exclude = input.Exclude };
        foreach (var (key, value) in input.Thresholds ?? []) definition.Thresholds[key] = value;
        foreach (var (id, value) in input.Severities ?? [])
        {
            // Numbers would pass Enum.TryParse.
            if (!Enum.GetNames<AuditSeverity>().Contains(value)) return BadRequest($"Unknown severity '{value}'.");
            definition.Severities[id] = Enum.Parse<AuditSeverity>(value);
        }
        name = profiles.Current.Contains(name) ? profiles.Current.Named(name).Name : name.Trim();
        var checkedOptions = new ProfileOptions();
        checkedOptions.Definitions[name] = definition;
        var result = validator.Validate(null, checkedOptions);
        if (result.Failed) return BadRequest(string.Join(" ", result.Failures));
        var row = await FindAsync(name, ct);
        if (revision.HasValue && revision != (row?.Id ?? Guid.Empty)) return Conflict("The profile changed. Reload Settings.");
        if (row != null) db.Remove(row);
        Store(null, row?.Key ?? DocumentProfiles.DefinitionKey + "." + name, DocumentProfiles.Serialize(definition), user.Id);
        return await ApplyAsync(ct);
    }

    /// <summary>Restores the original profile, or removes one that exists in Settings only.</summary>
    [HttpDelete("definitions/{name}")]
    public async Task<IActionResult> Reset(string name, CancellationToken ct, [FromQuery] Guid? revision = null)
    {
        if (await FindAsync(name, ct) is not { } row) return NotFound();
        if (revision.HasValue && revision != row.Id) return Conflict("The profile changed. Reload Settings.");
        var types = profiles.Current.TypesOf(name).ToArray();
        if (types.Length > 0 && !InFile(name) && !ProfileSet.IsSupplied(name))
            return Conflict($"The profile is assigned to {string.Join(", ", types)}.");
        db.Remove(row);
        return await ApplyAsync(ct);
    }

    private bool InFile(string name) => file.Value.Definitions.Keys.Contains(name, StringComparer.OrdinalIgnoreCase);

    // Names differ from each other in more than case, whatever the collation of the database is.
    private async Task<AuditSetting?> FindAsync(string name, CancellationToken ct) =>
        (await DocumentProfiles.DefinitionsAsync(db, ct)).GetValueOrDefault(name);

    private void Store(AuditSetting? row, string key, string json, int user)
    {
        if (row == null) db.Add(row = new AuditSetting { Id = Guid.NewGuid(), Key = key, ValueJson = "" });
        row.ValueJson = json;
        row.UpdatedAtUtc = DateTime.UtcNow;
        row.UpdatedByUserId = user;
    }

    private async Task<IActionResult> ApplyAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict("The profile changed. Reload Settings."); }
        await profiles.LoadAsync(db, ct);
        servers.RefreshAll(SettingsCacheRefresher.Id);
        return NoContent();
    }
}
