using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Detects more than one redirect for the page URL.</summary>
public sealed class HttpRedirectChainCheck : AuditCheckBase
{
    public override string Id => "tech.http.redirect-chain";
    public override string Title => "Redirect chain length";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects more than one redirect for the page URL";
    public override string Recommendation => "Redirect directly to the final URL";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var manual = ctx.Http is AuditClient cached ? cached.Cache.Client(ctx.Culture, false) : null;
        var client = manual ?? ctx.Http;
        var current = new Uri(ctx.Url);
        var seen = new HashSet<Uri>();
        var hops = 0;
        while (hops < 50)
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, current);
            using var response = await client.SendAsync(request, ct);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) ||
                response.Headers.Location is not { } location)
                break;

            hops++;
            var next = new Uri(current, location);
            var looped = !seen.Add(current);
            var insecure = current.Scheme == "https" && next.Scheme == "http";
            if ((looped || insecure) && RunScope.Reports(ctx, RunScope.PageStatus))
                return CheckResult.NotApplicable("The page status check reports this redirect");
            if (looped) break;
            current = next;
        }
        return hops > 1 ? CheckResult.Fail("URL {0} has {1} redirects in chain", ctx.Url, hops) : CheckResult.Pass();
    }
}
