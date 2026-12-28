using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Checks Search Console for brand mentions or generative search impressions.</summary>
public sealed class AiVisibilityGscCheck : AuditCheckBase
{
    public override string Id => "geo.ai-visibility.gsc";
    public override string Title => "Generative search visibility";
    public override AuditCategory Category => AuditCategory.Geo;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Checks Search Console for brand mentions or generative search impressions";
    public override string Recommendation => "Review search visibility and indexing for the site";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        if (!GeoHelpers.Integrations(ctx).GoogleSearchConsole.Enabled)
            return CheckResult.Skip("Google Search Console is disabled");
        if (ctx.Services.GetService<IGeoSearchReport>() is not { } client)
            return CheckResult.Skip("Generative AI report unavailable");

        CheckResult result;
        try
        {
            var report = await client.GetGenerativeAiReportAsync(ctx.SiteDomain, ct);
            result = report is not { } metrics ? CheckResult.Skip("Generative AI report unavailable")
                : metrics.BrandMentions > 0 || metrics.Impressions > 0 ? CheckResult.Pass()
                : CheckResult.Fail("No visibility in GSC Generative AI report for {0}", ctx.SiteDomain);
        }
        catch (HttpRequestException)
        {
            result = CheckResult.Error("Search Console unavailable or invalid response.");
        }
        if (client is not Integrations.GoogleSearchConsole.GscIntegration gsc) return result;
        object? daily;
        try
        {
            daily = await gsc.DailyAsync(ctx.SiteDomain, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // Search analytics availability is independent of the generative report.
            daily = new { hasError = true };
        }
        return daily == null ? result : Data.IntegrationEvidence.Attach(ctx, Id, result, daily);
    }
}
