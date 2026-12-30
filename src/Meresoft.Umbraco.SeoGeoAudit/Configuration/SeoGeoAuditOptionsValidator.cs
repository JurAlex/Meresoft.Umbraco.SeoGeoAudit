using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.Options;
using NCrontab;

namespace Meresoft.Umbraco.SeoGeoAudit.Configuration;

/// <summary>Validates scheduling, execution limits, thresholds and retention settings.</summary>
public sealed class SeoGeoAuditOptionsValidator : IValidateOptions<SeoGeoAuditOptions>
{
    private sealed record Limit(string Key, int Min, int Max, Func<SeoGeoAuditOptions, int> Get, Action<SeoGeoAuditOptions, int> Set);

    // appsettings.schema.json, docs/configuration.md and settings.element.ts state the same bounds.
    private static readonly Limit[] Limits =
    [
        new("Engine.MaxDegreeOfParallelism", 1, 16, o => o.Engine.MaxDegreeOfParallelism, (o, v) => o.Engine.MaxDegreeOfParallelism = v),
        new("Engine.AuditTimeoutMinutes", 5, 720, o => o.Engine.AuditTimeoutMinutes, (o, v) => o.Engine.AuditTimeoutMinutes = v),
        new("Engine.CheckTimeoutMinutes", 1, 60, o => o.Engine.CheckTimeoutMinutes, (o, v) => o.Engine.CheckTimeoutMinutes = v),
        new("Engine.MaxPagesPerRun", 1, 100_000, o => o.Engine.MaxPagesPerRun, (o, v) => o.Engine.MaxPagesPerRun = v),
        new("Engine.MaxLinksPerPage", 1, 10000, o => o.Engine.MaxLinksPerPage, (o, v) => o.Engine.MaxLinksPerPage = v),
        new("Engine.MaxImagesPerPage", 1, 10000, o => o.Engine.MaxImagesPerPage, (o, v) => o.Engine.MaxImagesPerPage = v),
        new("Engine.MaxLinkTargetsPerRun", 1, 1000000, o => o.Engine.MaxLinkTargetsPerRun, (o, v) => o.Engine.MaxLinkTargetsPerRun = v),
        new("Engine.MaxLinkRedirects", 0, 20, o => o.Engine.MaxLinkRedirects, (o, v) => o.Engine.MaxLinkRedirects = v),
        new("Storage.RetentionMonths", 1, 60, o => o.Storage.RetentionMonths, (o, v) => o.Storage.RetentionMonths = v),
        new("Storage.FixRollbackDays", 0, 365, o => o.Storage.FixRollbackDays, (o, v) => o.Storage.FixRollbackDays = v),
        new("Integrations.PageSpeedInsights.MaxPagesPerRun", 1, 10_000,
            o => o.Integrations.PageSpeedInsights.MaxPagesPerRun, (o, v) => o.Integrations.PageSpeedInsights.MaxPagesPerRun = v),
        new("Integrations.PageSpeedInsights.CacheHours", 0, 720,
            o => o.Integrations.PageSpeedInsights.CacheHours, (o, v) => o.Integrations.PageSpeedInsights.CacheHours = v),
        new("Thresholds.TitleLengthMin", 0, 1_000, o => o.Thresholds.TitleLengthMin, (o, v) => o.Thresholds.TitleLengthMin = v),
        new("Thresholds.TitleLengthMax", 1, 1_000, o => o.Thresholds.TitleLengthMax, (o, v) => o.Thresholds.TitleLengthMax = v),
        new("Thresholds.DescriptionLengthMin", 0, 5_000,
            o => o.Thresholds.DescriptionLengthMin, (o, v) => o.Thresholds.DescriptionLengthMin = v),
        new("Thresholds.DescriptionLengthMax", 1, 5_000,
            o => o.Thresholds.DescriptionLengthMax, (o, v) => o.Thresholds.DescriptionLengthMax = v),
        new("Thresholds.MinContentWords", 50, 10_000, o => o.Thresholds.MinContentWords, (o, v) => o.Thresholds.MinContentWords = v),
        new("Thresholds.MinInternalLinks", 0, 1_000, o => o.Thresholds.MinInternalLinks, (o, v) => o.Thresholds.MinInternalLinks = v),
        new("Thresholds.MaxImageSizeKb", 1, 102_400, o => o.Thresholds.MaxImageSizeKb, (o, v) => o.Thresholds.MaxImageSizeKb = v),
        new("Thresholds.MaxDomSize", 1, 100_000, o => o.Thresholds.MaxDomSize, (o, v) => o.Thresholds.MaxDomSize = v)
    ];
    internal const int MaxCredentialLength = 8192;

    public ValidateOptionsResult Validate(string? name, SeoGeoAuditOptions options)
    {
        if (options.Schedule == null || options.Engine == null || options.Scope?.ExcludePaths == null ||
            options.Scope.ExcludeDocumentTypes == null || options.Storage == null || options.Thresholds == null ||
            options.Integrations?.PageSpeedInsights == null || options.Integrations.GoogleSearchConsole == null ||
            options.Integrations.GoogleBusinessProfile == null)
            return ValidateOptionsResult.Fail("Audit settings must contain all required groups and lists.");

        var errors = new List<string>();
        var cron = options.Schedule.Cron;
        if (string.IsNullOrWhiteSpace(cron) || cron.Length > 256 || CrontabSchedule.TryParse(cron) is null)
            errors.Add("Schedule.Cron must be a valid five-field cron expression.");
        foreach (var limit in Limits)
            if (limit.Get(options) is var value && (value < limit.Min || value > limit.Max))
                errors.Add($"{limit.Key} must be between {limit.Min} and {limit.Max}.");
        if (!options.Scope.ExcludePaths.All(IsPath))
            errors.Add("Scope.ExcludePaths must contain paths that start with a slash, such as /private. " +
                "An empty path or a single slash would exclude the whole site.");

        var providers = options.Integrations;
        string[] credentials = [providers.GoogleSearchConsole.ClientId, providers.GoogleSearchConsole.ClientSecret,
            providers.PageSpeedInsights.ApiKey, providers.GoogleBusinessProfile.ClientId, providers.GoogleBusinessProfile.ClientSecret];
        if (credentials.Any(value => value == null || value.Length > MaxCredentialLength))
            errors.Add($"Provider credentials must be strings of at most {MaxCredentialLength} characters.");

        var thresholds = options.Thresholds;
        if (thresholds.TitleLengthMin >= thresholds.TitleLengthMax)
            errors.Add("Thresholds.TitleLengthMin must be less than TitleLengthMax.");
        if (thresholds.DescriptionLengthMin >= thresholds.DescriptionLengthMax)
            errors.Add("Thresholds.DescriptionLengthMin must be less than DescriptionLengthMax.");

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static bool IsPath(string? path) =>
        path is ['/', ..] && path.Trim('/').Length > 0 && !path.Any(c => char.IsWhiteSpace(c) || c is '?' or '#');

    /// <summary>
    /// Brings settings saved by an earlier version within the current bounds and returns the changed keys.
    /// Rejecting them instead would leave no working settings page to correct them on.
    /// </summary>
    internal static List<string> Correct(SeoGeoAuditOptions options)
    {
        var changed = new List<string>();
        foreach (var limit in Limits)
        {
            var value = limit.Get(options);
            var bounded = Math.Clamp(value, limit.Min, limit.Max);
            if (bounded == value) continue;
            limit.Set(options, bounded);
            changed.Add(limit.Key);
        }
        var paths = options.Scope.ExcludePaths.Where(IsPath).ToArray();
        if (paths.Length != options.Scope.ExcludePaths.Length)
        {
            options.Scope.ExcludePaths = paths;
            changed.Add("Scope.ExcludePaths");
        }

        // Only clamping can break the order of a saved pair, so its keys are already listed.
        var (thresholds, defaults) = (options.Thresholds, new SeoGeoAuditOptions().Thresholds);
        if (thresholds.TitleLengthMin >= thresholds.TitleLengthMax)
            (thresholds.TitleLengthMin, thresholds.TitleLengthMax) = (defaults.TitleLengthMin, defaults.TitleLengthMax);
        if (thresholds.DescriptionLengthMin >= thresholds.DescriptionLengthMax)
            (thresholds.DescriptionLengthMin, thresholds.DescriptionLengthMax) = (defaults.DescriptionLengthMin, defaults.DescriptionLengthMax);
        return changed;
    }
}
