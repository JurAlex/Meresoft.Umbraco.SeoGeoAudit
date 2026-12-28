using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.Options;
using NCrontab;

namespace Meresoft.Umbraco.SeoGeoAudit.Configuration;

/// <summary>Validates scheduling, execution limits, thresholds and retention settings.</summary>
public sealed class SeoGeoAuditOptionsValidator : IValidateOptions<SeoGeoAuditOptions>
{
    public ValidateOptionsResult Validate(string? name, SeoGeoAuditOptions options)
    {
        var errors = new List<string>();
        var cron = options.Schedule.Cron;
        if (string.IsNullOrWhiteSpace(cron) || CrontabSchedule.TryParse(cron) is null)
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

        if (options.Engine.MaxPagesPerRun < 1 || options.Integrations.PageSpeedInsights.MaxPagesPerRun < 1)
            errors.Add("Engine and PageSpeedInsights MaxPagesPerRun must be positive.");
        var thresholds = options.Thresholds;
        if (thresholds.TitleLengthMin >= thresholds.TitleLengthMax)
            errors.Add("Thresholds.TitleLengthMin must be less than TitleLengthMax.");
        if (thresholds.DescriptionLengthMin >= thresholds.DescriptionLengthMax)
            errors.Add("Thresholds.DescriptionLengthMin must be less than DescriptionLengthMax.");
        if (thresholds.MinContentWords < 50)
            errors.Add("Thresholds.MinContentWords must be at least 50.");

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
