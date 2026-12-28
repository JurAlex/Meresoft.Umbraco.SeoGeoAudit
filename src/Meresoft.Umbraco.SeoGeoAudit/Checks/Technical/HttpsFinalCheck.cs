using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks the final URL after redirects.</summary>
public sealed class HttpsFinalCheck : AuditCheckBase
{
    public override string Id => "tech.https.final";
    public override string Title => "Page served over HTTPS";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Final URL after redirects must be HTTPS";
    public override string Recommendation => "Configure HTTPS redirect in web.config or reverse proxy";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Head, ctx.Url);
        using var resp = await ctx.Http.SendAsync(req, ct);
        var finalUri = resp.RequestMessage?.RequestUri;
        if (finalUri is null || !finalUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            return CheckResult.Fail("Page served over {0}", finalUri?.Scheme ?? "unknown");
        return CheckResult.Pass();
    }
}
