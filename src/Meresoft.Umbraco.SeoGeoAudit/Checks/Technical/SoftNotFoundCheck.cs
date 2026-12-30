using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks that an address that does not exist answers with HTTP 404.</summary>
public sealed class SoftNotFoundCheck : AuditCheckBase
{
    public override string Id => "tech.http.soft-404";
    public override string Title => "Missing page status";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override string Description => "Checks that an address that does not exist answers with HTTP 404 or 410";
    public override string Recommendation => "Return HTTP 404 for missing pages instead of a normal page or a redirect";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var url = $"{ctx.SiteDomain}/seogeoaudit-{Guid.NewGuid():N}";
        using var response = await ctx.Http.GetAsync(url, ct);
        var status = (int)response.StatusCode;
        if (status is 404 or 410) return CheckResult.Pass();
        if (status is >= 200 and < 300 or >= 500)
            return CheckResult.Fail("An address that does not exist answered HTTP {0} at {1}", status, response.RequestMessage?.RequestUri?.AbsoluteUri ?? url);
        return CheckResult.Skip($"An address that does not exist answered HTTP {status}");
    }
}
