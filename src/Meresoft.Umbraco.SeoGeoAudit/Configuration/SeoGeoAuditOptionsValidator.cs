using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.Options;
using NCrontab;

namespace Meresoft.Umbraco.SeoGeoAudit.Configuration;

/// <summary>Validates scheduling, execution limits, thresholds and retention settings.</summary>
public sealed class SeoGeoAuditOptionsValidator : IValidateOptions<SeoGeoAuditOptions>
{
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

        void Range(string key, int value, int min, int max)
        {
            if (value < min || value > max)
                errors.Add($"{key} must be between {min} and {max}.");
        }

        Range("Engine.MaxDegreeOfParallelism", options.Engine.MaxDegreeOfParallelism, 1, 16);
        Range("Engine.AuditTimeoutMinutes", options.Engine.AuditTimeoutMinutes, 5, 720);
        Range("Engine.CheckTimeoutMinutes", options.Engine.CheckTimeoutMinutes, 1, 60);
        Range("Storage.RetentionMonths", options.Storage.RetentionMonths, 1, 60);
        Range("Storage.FixRollbackDays", options.Storage.FixRollbackDays, 0, 365);

        Range("Engine.MaxLinksPerPage", options.Engine.MaxLinksPerPage, 1, 10000);
        Range("Engine.MaxImagesPerPage", options.Engine.MaxImagesPerPage, 1, 10000);
        Range("Engine.MaxLinkTargetsPerRun", options.Engine.MaxLinkTargetsPerRun, 1, 1000000);
        Range("Engine.MaxLinkRedirects", options.Engine.MaxLinkRedirects, 0, 20);
        Range("Engine.MaxPagesPerRun", options.Engine.MaxPagesPerRun, 1, 1_000_000);
        var psi = options.Integrations.PageSpeedInsights;
        Range("PageSpeedInsights.MaxPagesPerRun", psi.MaxPagesPerRun, 1, 1_000_000);
        Range("PageSpeedInsights.CacheHours", psi.CacheHours, 0, 8760);
        var search = options.Integrations.GoogleSearchConsole;
        if (new[] { search.ClientId, search.ClientSecret, psi.ApiKey }.Any(v => v == null || v.Length > MaxCredentialLength))
            errors.Add($"Provider credentials must be strings of at most {MaxCredentialLength} characters.");
        if (options.Scope.ExcludePaths.Any(path => string.IsNullOrWhiteSpace(path) || !path.StartsWith('/') ||
            path != path.Trim() || path.IndexOfAny(['?', '#']) >= 0))
            errors.Add("Each excluded path must start with / and contain no query, fragment or surrounding whitespace.");
        var thresholds = options.Thresholds;
        Range("Thresholds.TitleLengthMin", thresholds.TitleLengthMin, 0, int.MaxValue);
        Range("Thresholds.DescriptionLengthMin", thresholds.DescriptionLengthMin, 0, int.MaxValue);
        Range("Thresholds.MinInternalLinks", thresholds.MinInternalLinks, 0, int.MaxValue);
        Range("Thresholds.MaxImageSizeKb", thresholds.MaxImageSizeKb, 1, int.MaxValue / 1024);
        Range("Thresholds.MaxDomSize", thresholds.MaxDomSize, 1, int.MaxValue);
        if (thresholds.TitleLengthMin >= thresholds.TitleLengthMax)
            errors.Add("Thresholds.TitleLengthMin must be less than TitleLengthMax.");
        if (thresholds.DescriptionLengthMin >= thresholds.DescriptionLengthMax)
            errors.Add("Thresholds.DescriptionLengthMin must be less than DescriptionLengthMax.");
        if (thresholds.MinContentWords < 50)
            errors.Add("Thresholds.MinContentWords must be at least 50.");

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
