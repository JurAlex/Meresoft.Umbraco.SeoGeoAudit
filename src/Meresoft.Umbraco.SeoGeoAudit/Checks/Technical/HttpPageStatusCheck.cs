using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Requires every audited page to open.</summary>
public sealed class HttpPageStatusCheck : AuditCheckBase
{
    public override string Id => "tech.http.page-status";
    public override string Title => "Page response";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Requires every published page to open without an HTTP error or a redirect loop";
    public override string Recommendation => "Restore the page, correct its redirects or unpublish it";

    private const int MaxHops = 50;

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        try
        {
            // Other checks read the same response, so a page that opens costs no request.
            using var response = await ctx.Http.GetAsync(ctx.Url, ct);
            var page = new Uri(ctx.Url);
            var direct = response.RequestMessage?.RequestUri is not { } final || final == page;
            if (Location(response, page) == null && (direct || (int)response.StatusCode < 400))
                return Judge(ctx, (int)response.StatusCode, []);
        }
        catch (HttpRequestException)
        {
            // Either a redirect loop or a network failure. The steps below tell them apart.
        }
        return await TraceAsync(ctx, ct);
    }

    private static CheckResult Judge(AuditContext ctx, int status, IReadOnlyList<Uri> chain) => status switch
    {
        // The site limits requests. That says nothing about the page.
        429 => CheckResult.Skip("The site answered HTTP 429 (too many requests)"),
        >= 400 when chain.Count > 1 => CheckResult.Fail("Page {0} returned HTTP {1} after redirects: {2}", ctx.Url, status, Show(chain)),
        >= 400 => CheckResult.Fail("Page {0} returned HTTP {1}", ctx.Url, status),
        _ => CheckResult.Pass()
    };

    private static async Task<CheckResult> TraceAsync(AuditContext ctx, CancellationToken ct)
    {
        using var manual = (ctx.Http as AuditClient)?.Cache.Client(ctx.Culture, false);
        var client = manual ?? ctx.Http;
        var chain = new List<Uri> { new(ctx.Url) };
        while (true)
        {
            using var response = await client.GetAsync(chain[^1], ct);
            if (Location(response, chain[^1]) is not { } next) return Judge(ctx, (int)response.StatusCode, chain);
            var looped = chain.Contains(next) || chain.Count > MaxHops;
            var insecure = chain[^1].Scheme == "https" && next.Scheme == "http";
            chain.Add(next);
            if (looped) return CheckResult.Fail("Page {0} is in a redirect loop: {1}", ctx.Url, Show(chain));
            if (insecure) return CheckResult.Fail("Page {0} redirects from HTTPS to HTTP: {1}", ctx.Url, Show(chain));
        }
    }

    private static Uri? Location(HttpResponseMessage response, Uri current) =>
        (int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location
            ? new Uri(current, location) : null;

    private static string Show(IReadOnlyList<Uri> chain)
    {
        var urls = chain.Select(uri => uri.AbsoluteUri);
        return string.Join(" → ", chain.Count <= 6 ? urls : [.. urls.Take(5), "…", chain[^1].AbsoluteUri]);
    }
}
