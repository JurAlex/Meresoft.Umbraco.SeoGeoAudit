using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Checks for an HTTP 200 response at /llms.txt.</summary>
public sealed class LlmsTxtExistsCheck : AuditCheckBase
{
    public override string Id => "geo.llms-txt.exists";
    public override string Title => "llms.txt availability";
    public override AuditCategory Category => AuditCategory.Geo;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Checks for an HTTP 200 response at /llms.txt";
    public override string Recommendation => "Publish llms.txt at the site root";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync($"{ctx.SiteDomain}/llms.txt", ct);
        return response.StatusCode == System.Net.HttpStatusCode.OK
            ? CheckResult.Pass() : CheckResult.Fail("llms.txt not found at /llms.txt");
    }
}
