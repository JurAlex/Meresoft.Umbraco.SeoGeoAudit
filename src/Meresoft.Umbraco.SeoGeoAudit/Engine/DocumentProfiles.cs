using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Checks that have no meaning for a kind of page, its own thresholds and severities.</summary>
internal sealed record DocumentProfile(string Name, FrozenSet<string> Exclude, IReadOnlyDictionary<string, int> Thresholds)
{
    internal IReadOnlyDictionary<string, AuditSeverity> Severities { get; init; } = FrozenDictionary<string, AuditSeverity>.Empty;

    /// <summary>Only page checks can be listed, so the severity of site checks never depends on the page.</summary>
    internal AuditSeverity Severity(IAuditCheck check) => Severities.TryGetValue(check.Id, out var severity) ? severity : check.Severity;

    internal string Reason => $"Not applicable to the {Name} profile";

    internal IReadOnlyDictionary<string, string> Limits(IReadOnlyDictionary<string, string> defaults)
    {
        if (Thresholds.Count == 0) return defaults;
        var limits = new Dictionary<string, string>(defaults, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in Thresholds) limits[key] = value.ToString(CultureInfo.InvariantCulture);
        return limits;
    }
}

/// <summary>An immutable set of profiles and mappings. A run keeps the set it started with.</summary>
internal sealed class ProfileSet
{
    internal const string Default = "default";
    internal const int MaxNameLength = 50;

    private static readonly string[] Editorial =
    [
        "content.author.present", "content.author.schema", "content.published-date", "content.updated-date", "content.freshness",
        "content.faq.block", "content.question-headings", "content.citations", "geo.quotes.data-backed", "geo.topic-depth"
    ];

    private static readonly Dictionary<string, string[]> Supplied = new()
    {
        [Default] = [], ["article"] = ["schema.product"], ["product"] = [.. Editorial, "schema.article"],
        ["home"] = [.. Editorial, "schema.article", "schema.product"],
        ["listing"] = [.. Editorial, "content.thin"], ["contact"] = [.. Editorial, "content.thin"]
    };

    private readonly Dictionary<string, DocumentProfile> profiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> types = new(StringComparer.OrdinalIgnoreCase);

    internal ProfileSet(ProfileOptions options, IReadOnlyDictionary<string, string>? saved = null)
    {
        foreach (var name in Supplied.Keys.Union(options.Definitions.Keys, StringComparer.OrdinalIgnoreCase))
        {
            var custom = options.Definitions.FirstOrDefault(d => d.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
            profiles[name] = new DocumentProfile(name,
                (custom?.Exclude ?? Supplied.GetValueOrDefault(name) ?? []).ToFrozenSet(StringComparer.OrdinalIgnoreCase),
                custom?.Thresholds ?? [])
            {
                Severities = (custom?.Severities ?? []).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase)
            };
        }
        foreach (var (type, profile) in options.DocumentTypes.Concat(saved ?? new Dictionary<string, string>()))
            if (Contains(profile)) types[type] = profile;
    }

    internal IEnumerable<string> MappedTypes => types.Where(t => !t.Value.Equals(Default, StringComparison.OrdinalIgnoreCase)).Select(t => t.Key);
    internal IEnumerable<DocumentProfile> All => profiles.Values;
    internal IEnumerable<string> TypesOf(string profile) =>
        types.Where(t => t.Value.Equals(profile, StringComparison.OrdinalIgnoreCase)).Select(t => t.Key).Order(StringComparer.Ordinal);
    internal static bool IsSupplied(string name) => Supplied.ContainsKey(name.ToLowerInvariant());
    internal bool Contains(string name) => profiles.ContainsKey(name);
    internal DocumentProfile Named(string name) => profiles[name];
    internal DocumentProfile For(string? type) => profiles[type == null ? Default : types.GetValueOrDefault(type, Default)];
}

/// <summary>Current profiles and mappings. The ones saved in Settings replace those from the configuration file.</summary>
public sealed class DocumentProfiles(IOptions<ProfileOptions> file, ILogger<DocumentProfiles> logger)
{
    internal const string Key = "Profiles";
    internal const string DefinitionKey = "ProfileDefinitions";
    private const string PreviewKey = "ProfileDefinition";

    // Read preview profiles without rewriting settings during startup. Released names take precedence.
    internal static async Task<Dictionary<string, AuditSetting>> DefinitionsAsync(AuditDbContext db, CancellationToken ct)
    {
        var rows = await db.AuditSettings.Where(s => s.SiteId == null && s.Culture == null &&
            (s.Key.StartsWith(DefinitionKey + ".") || s.Key.StartsWith(PreviewKey + "."))).ToListAsync(ct);
        var selected = new Dictionary<string, AuditSetting>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows.OrderBy(r => r.Key.StartsWith(DefinitionKey + ".", StringComparison.OrdinalIgnoreCase)))
            selected[row.Key[(row.Key.IndexOf('.') + 1)..]] = row;
        return selected;
    }

    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private volatile ProfileSet? current;

    internal ProfileSet Current => current ??= new ProfileSet(file.Value);

    /// <summary>Mappings saved in Settings.</summary>
    internal IReadOnlyDictionary<string, string> Saved { get; private set; } = new Dictionary<string, string>();

    /// <summary>Names of the profiles saved in Settings.</summary>
    internal IReadOnlySet<string> SavedDefinitions { get; private set; } = new HashSet<string>();

    internal IReadOnlyDictionary<string, Guid> Revisions { get; private set; } = new Dictionary<string, Guid>();

    internal static string Serialize(ProfileDefinition definition) => JsonSerializer.Serialize(definition, Json);

    internal async Task LoadAsync(AuditDbContext db, CancellationToken ct)
    {
        var revisions = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var definitions = new Dictionary<string, ProfileDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, row) in await DefinitionsAsync(db, ct))
        {
            revisions[name] = row.Id;
            ProfileDefinition? definition = null;
            try { definition = JsonSerializer.Deserialize<ProfileDefinition>(row.ValueJson, Json); }
            catch (JsonException) { }
            // Names of checks that no longer exist have no effect, so an older definition stays usable.
            if (definition is { Thresholds: not null, Severities: not null }) definitions[name] = definition;
            else logger.LogWarning("Ignored the damaged audit profile {Profile}", name);
        }
        var options = new ProfileOptions { DocumentTypes = file.Value.DocumentTypes };
        foreach (var (name, definition) in file.Value.Definitions.Concat(definitions)) options.Definitions[name] = definition;

        var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var known = new ProfileSet(options);
        foreach (var row in await db.AuditSettings.AsNoTracking().Where(s => s.Key.StartsWith(Key + ".") && s.SiteId == null).ToListAsync(ct))
        {
            var type = row.Key[(Key.Length + 1)..];
            string? profile = null;
            try { profile = JsonSerializer.Deserialize<string>(row.ValueJson); }
            catch (JsonException) { }
            // The profile may have been removed from the file since. An audit must still start.
            if (profile != null && known.Contains(profile)) saved[type] = profile;
            else logger.LogWarning("Ignored the saved audit profile of document type {DocumentType}", type);
        }
        Saved = saved;
        Revisions = revisions;
        SavedDefinitions = definitions.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        current = new ProfileSet(options, saved);
    }
}
