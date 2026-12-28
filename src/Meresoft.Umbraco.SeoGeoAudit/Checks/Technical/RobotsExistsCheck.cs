using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks that robots.txt returns HTTP 200 with a text content type.</summary>
public sealed class RobotsExistsCheck : AuditCheckBase
{
    public override string Id => "tech.robots.exists";
    public override string Title => "robots.txt accessibility";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks that robots.txt returns HTTP 200 with a text content type";
    public override string Recommendation => "Serve /robots.txt with the correct MIME type";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync($"{ctx.SiteDomain}/robots.txt", ct);
        var type = response.Content.Headers.ContentType?.MediaType;
        return (int)response.StatusCode == 200 && type?.Contains("text", StringComparison.OrdinalIgnoreCase) == true
            ? CheckResult.Pass()
            : CheckResult.Fail("robots.txt not accessible at /robots.txt (status {0})", (int)response.StatusCode);
    }
}
