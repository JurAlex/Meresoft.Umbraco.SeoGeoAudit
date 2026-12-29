using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Configuration;

/// <summary>Audit profiles and the document types that use them.</summary>
public sealed class ProfileOptions
{
    /// <summary>Profile name by document type alias. Other types use the default profile.</summary>
    public Dictionary<string, string> DocumentTypes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Additional profiles and changes to the supplied ones.</summary>
    public Dictionary<string, ProfileDefinition> Definitions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Page checks without a meaning for the profile, and limits that differ from the site settings.</summary>
public sealed class ProfileDefinition
{
    /// <summary>IDs of inapplicable page checks. When set, replaces the list of a supplied profile.</summary>
    public string[]? Exclude { get; set; }

    /// <summary>Threshold values by name.</summary>
    public Dictionary<string, int> Thresholds { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Severity by page check ID. Other checks keep their own.</summary>
    public Dictionary<string, AuditSeverity> Severities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Rejects unknown profiles, checks and thresholds at startup.</summary>
public sealed class ProfileOptionsValidator(IServiceScopeFactory scopes) : IValidateOptions<ProfileOptions>
{
    public ValidateOptionsResult Validate(string? name, ProfileOptions options)
    {
        using var scope = scopes.CreateScope();
        var checks = scope.ServiceProvider.GetRequiredService<IAuditCheckRegistry>();
        var limits = AuditRunner.BuildThresholds(scope.ServiceProvider.GetRequiredService<IOptions<SeoGeoAuditOptions>>().Value);
        var profiles = new ProfileSet(options);
        var errors = new List<string>();
        foreach (var (type, profile) in options.DocumentTypes)
            if (!profiles.Contains(profile)) errors.Add($"Profiles.DocumentTypes.{type} names the unknown profile '{profile}'.");
        foreach (var (key, definition) in options.Definitions)
        {
            var path = $"Profiles.Definitions.{key}";
            if (string.IsNullOrWhiteSpace(key) || key.Length > ProfileSet.MaxNameLength)
                errors.Add($"{path} must have a name of at most {ProfileSet.MaxNameLength} characters.");
            void PageCheck(string list, string id)
            {
                if (checks.GetById(id) is not { } check) errors.Add($"{path}.{list} contains the unknown check '{id}'.");
                else if (!CheckScopes.IsPage(check.Id)) errors.Add($"{path}.{list} contains '{id}', which does not check a page.");
            }
            foreach (var id in definition.Exclude ?? []) PageCheck("Exclude", id);
            foreach (var (id, severity) in definition.Severities)
            {
                PageCheck("Severities", id);
                if (!Enum.IsDefined(severity)) errors.Add($"{path}.Severities.{id} must be Critical, Warning, Info or Recommendation.");
            }
            foreach (var (threshold, value) in definition.Thresholds)
                if (!limits.ContainsKey(threshold)) errors.Add($"{path}.Thresholds contains the unknown threshold '{threshold}'.");
                else if (value < 0) errors.Add($"{path}.Thresholds.{threshold} must not be negative.");
            var effective = profiles.Named(key).Limits(limits);
            foreach (var pair in new[] { "TitleLength", "DescriptionLength" })
                if (int.Parse(effective[pair + "Min"]) >= int.Parse(effective[pair + "Max"]))
                    errors.Add($"{path}.Thresholds.{pair}Min must be less than {pair}Max.");
        }
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
