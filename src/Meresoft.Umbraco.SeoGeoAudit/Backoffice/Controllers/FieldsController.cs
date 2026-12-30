using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Models;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Loads diagnostic field mappings from the existing settings keys.</summary>
public sealed class FieldOverrides(IOptionsMonitor<PropertyMappingOptions> defaults) : IOptions<PropertyMappingOptions>
{
    internal const string Key = "AutoFix.Fields";
    private volatile PropertyMappingOptions? current;
    public PropertyMappingOptions Value => current ?? defaults.CurrentValue;

    internal async Task LoadAsync(AuditDbContext db, CancellationToken ct)
    {
        var entries = await db.AuditSettings.AsNoTracking().Where(s => s.Key.StartsWith(Key + ".") && s.SiteId == null).ToListAsync(ct);
        var settings = JsonSerializer.Deserialize<PropertyMappingOptions>(JsonSerializer.Serialize(defaults.CurrentValue))!;
        foreach (var row in entries)
        {
            var type = row.Key[(Key.Length + 1)..];
            if (!settings.Types.TryGetValue(type, out var mappings)) settings.Types[type] = mappings = new();
            mappings[row.Culture!] = JsonSerializer.Deserialize<PropertyAliases>(row.ValueJson)!;
        }
        current = settings;
    }
}

/// <summary>Lists compatible properties and updates SEO field mappings by type and language.</summary>
[Authorize(Policy = SeoGeoAuditPermissions.Settings)]
[Route("umbraco/management/api/v1/seogeoaudit/settings/fields")]
public sealed class FieldsController(AuditDbContext db, FieldOverrides fields, IContentTypeService documents,
    IBackOfficeSecurityAccessor security, DistributedCache servers) : AuditControllerBase
{
    private static readonly string[] TextEditors = ["Umbraco.TextBox", "Umbraco.TextArea"];
    // Rich text can hold page content only. Its markup never equals a title or a heading.
    private static readonly string[] BodyEditors = [.. TextEditors, Constants.PropertyEditors.Aliases.RichText];

    private Task<Dictionary<string, string[]>> TypesAsync(string[] editors, CancellationToken ct) => Task.Run(() =>
        documents.GetAll()
            .GroupBy(t => t.Alias).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single().CompositionPropertyTypes
                .Where(f => editors.Contains(f.PropertyEditorAlias))
                .Select(f => f.Alias).Distinct().Order().ToArray()), ct);

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(new
    {
        types = await TypesAsync(TextEditors, ct), body = await TypesAsync(BodyEditors, ct), mappings = fields.Value.Types
    });

    [HttpPut]
    public async Task<IActionResult> Put(string type, string culture, PropertyAliases mapping, CancellationToken ct)
    {
        if (security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        if (culture.Length > 20 || culture != "*" && !System.Text.RegularExpressions.Regex.IsMatch(culture, "^[a-zA-Z0-9-]+$") ||
            !(await TypesAsync(TextEditors, ct)).TryGetValue(type, out var allowed)) return BadRequest();
        string[]?[] lists = [mapping.Title, mapping.Description, mapping.Heading];
        if (lists.Any(list => list != null && list.Any(alias => !allowed.Contains(alias))) ||
            mapping.Body?.Except((await TypesAsync(BodyEditors, ct))[type]).Any() == true) return BadRequest();
        var key = FieldOverrides.Key + "." + type;
        var row = await db.AuditSettings.SingleOrDefaultAsync(s => s.Key == key && s.SiteId == null && s.Culture == culture, ct);
        if (row == null)
        {
            row = new AuditSetting { Id = Guid.NewGuid(), Key = key, Culture = culture, ValueJson = "{}" };
            db.Add(row);
        }
        row.ValueJson = JsonSerializer.Serialize(mapping);
        row.UpdatedAtUtc = DateTime.UtcNow;
        row.UpdatedByUserId = user.Id;
        await db.SaveChangesAsync(ct);
        await fields.LoadAsync(db, ct);
        servers.RefreshAll(SettingsCacheRefresher.Id);
        return NoContent();
    }
}
