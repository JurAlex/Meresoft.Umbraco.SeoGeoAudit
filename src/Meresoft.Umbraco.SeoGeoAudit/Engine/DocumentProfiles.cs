using System.Collections.Frozen;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using System.Globalization;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Checks that have no meaning for a kind of page, and its own thresholds.</summary>
internal sealed record DocumentProfile(string Name, FrozenSet<string> Exclude, IReadOnlyDictionary<string, int> Thresholds)
{
    internal IReadOnlyDictionary<string, string> Severities { get; init; } = FrozenDictionary<string, string>.Empty;
    internal AuditSeverity Severity(IAuditCheck check) => Severities.TryGetValue(check.Id, out var value)
        ? Enum.Parse<AuditSeverity>(value, true) : check.Severity;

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
                (custom?.Thresholds ?? []).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase))
            {
                Severities = (custom?.Severities ?? []).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase)
            };
        }
        foreach (var (type, profile) in options.DocumentTypes.Concat(saved ?? new Dictionary<string, string>()))
            if (Contains(profile)) types[type] = profile;
    }

    internal IEnumerable<string> MappedTypes => types.Where(t => !t.Value.Equals(Default, StringComparison.OrdinalIgnoreCase)).Select(t => t.Key);
    internal IEnumerable<DocumentProfile> All => profiles.Values;
    internal bool Contains(string name) => profiles.ContainsKey(name);
    internal DocumentProfile Named(string name) => profiles[name];
    internal DocumentProfile For(string? type) => profiles[type == null ? Default : types.GetValueOrDefault(type, Default)];
}

/// <summary>Current profiles from the configuration file and the mappings saved in Settings.</summary>
public sealed class DocumentProfiles(IOptions<ProfileOptions> file, ILogger<DocumentProfiles> logger)
{
    internal const string Key = "Profiles";
    internal const string Prefix = "ProfileDefinition.";
    internal SemaphoreSlim Writer { get; } = new(1, 1);
    internal IReadOnlyDictionary<string, Guid> Revisions { get; private set; } = new Dictionary<string, Guid>();
    private readonly IValidateOptions<ProfileOptions>? validator;

    /// <summary>Validates stored definitions against the active page checks.</summary>
    public DocumentProfiles(IOptions<ProfileOptions> file, ILogger<DocumentProfiles> logger,
        IValidateOptions<ProfileOptions> validator) : this(file, logger) => this.validator = validator;

    private volatile ProfileSet? current;

    internal ProfileSet Current => current ??= new ProfileSet(file.Value);

    /// <summary>Mappings saved in Settings.</summary>
    internal IReadOnlyDictionary<string, string> Saved { get; private set; } = new Dictionary<string, string>();

    internal async Task LoadAsync(AuditDbContext db, CancellationToken ct)
    {
        var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var effective = new ProfileOptions { DocumentTypes = file.Value.DocumentTypes };
        foreach (var pair in file.Value.Definitions) effective.Definitions.Add(pair.Key, pair.Value);
        var supplied = new ProfileSet(file.Value);
        var revisions = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var definitions = await db.AuditSettings.AsNoTracking().Where(s => s.Key.StartsWith(Prefix) &&
            s.SiteId == null && s.Culture == null).ToListAsync(ct);
        foreach (var row in definitions)
        {
            var name = row.Key[Prefix.Length..];
            try
            {
                if (!supplied.Contains(name) && JsonSerializer.Deserialize<ProfileDefinition>(row.ValueJson) is { } definition &&
                    definition.Thresholds != null && definition.Severities != null && definition.Exclude?.Any(string.IsNullOrWhiteSpace) != true &&
                    validator?.Validate(null, new ProfileOptions { Definitions = { [name] = definition } }).Succeeded == true)
                {
                    effective.Definitions[name] = definition;
                    revisions[name] = row.Id;
                    continue;
                }
            }
            catch (JsonException) { }
            logger.LogWarning("Ignored invalid stored audit profile {Name}", name);
        }
        var known = new ProfileSet(effective);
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
        current = new ProfileSet(effective, saved);
    }
}
