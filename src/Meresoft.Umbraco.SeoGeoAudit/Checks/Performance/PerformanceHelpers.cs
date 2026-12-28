using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Retrieves PageSpeed Insights metrics for a page and device strategy.</summary>
public interface IPageSpeedInsightsClient
{
    Task<PsiResult> GetAsync(string url, string strategy, CancellationToken ct);
}

/// <summary>PageSpeed metrics with LCP, FCP and TTFB in seconds and INP in milliseconds.</summary>
public sealed record PsiResult(decimal? Lcp, decimal? Inp, decimal? Cls, decimal? Fcp, decimal? Ttfb,
    bool HasErrors, string? ErrorMessage)
{
    internal string? StrategiesJson { get; init; }

    internal CheckResult Record(CheckResult result) => new()
    {
        Status = result.Status, Message = result.Message, DetailsJson = StrategiesJson
    };

    /// <summary>Indicates that no measurement was available.</summary>
    public static PsiResult Empty { get; } = new(null, null, null, null, null, true, "unavailable");
}

/// <summary>Provides measurements and limits used by performance checks.</summary>
public static class PerformanceHelpers
{
    /// <summary>Requests both strategies and falls back to mobile when desktop reports errors.</summary>
    public static async Task<PsiResult> GetPsiAsync(AuditContext ctx, CancellationToken ct)
    {
        if (ctx.Services.GetService<IOptions<SeoGeoAuditOptions>>()?.Value.Integrations.PageSpeedInsights.Enabled == false)
            return PsiResult.Empty;
        async Task<PsiResult> LoadAsync()
        {
            var client = ctx.Services.GetRequiredService<IPageSpeedInsightsClient>();
            var desktop = await client.GetAsync(ctx.Url, "desktop", ct);
            var mobile = await client.GetAsync(ctx.Url, "mobile", ct);
            var main = desktop.HasErrors ? mobile : desktop;
            return main with { StrategiesJson = System.Text.Json.JsonSerializer.Serialize(new { mobile, desktop }) };
        }
        return ctx.Http is AuditClient http
            ? await http.Cache.Metrics.GetAsync((ctx.Page?.Id, ctx.Url, ctx.Culture), LoadAsync, r => r.HasErrors ? 0 : 512, ct)
            : await LoadAsync();
    }

    internal static int Threshold(AuditContext ctx, string key, int fallback) =>
        ctx.Thresholds.TryGetValue(key, out var value) && int.TryParse(value, out var limit) ? limit : fallback;
}
