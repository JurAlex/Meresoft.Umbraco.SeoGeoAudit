using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks that each translated page links back to the original culture.</summary>
public sealed class HreflangReciprocalCheck : AuditCheckBase
{
    public override string Id => "tech.hreflang.reciprocal";
    public override string Title => "Reciprocal language alternates";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks that each translated page links back to the original culture";
    public override string Recommendation => "Add a reverse hreflang link on the alternate page";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
        const string selector = "link[rel~='alternate' i][hreflang][href]";
        var page = new Uri(ctx.Url);
        void Add(string target, string note) => found.Add(target, note, "hreflang {0}->{1} not reciprocated from {1}", ctx.Url, target);
        foreach (var link in document.QuerySelectorAll(selector))
        {
            if (found.Full) return;
            var href = link.GetAttribute("href")!;
            if (!Uri.TryCreate(page, href, out var target) || target.Scheme is not ("http" or "https"))
            {
                Add(href, "invalid address");
                continue;
            }

            using var response = await ctx.Http.GetAsync(target, ct);
            if (!response.IsSuccessStatusCode)
            {
                Add(target.ToString(), $"HTTP {(int)response.StatusCode}");
                continue;
            }

            using var alternate = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));
            var baseUri = response.RequestMessage?.RequestUri ?? target;
            if (!alternate.QuerySelectorAll(selector).Any(back =>
                    string.Equals(back.GetAttribute("hreflang"), ctx.Culture, StringComparison.OrdinalIgnoreCase) &&
                    Uri.TryCreate(baseUri, back.GetAttribute("href"), out var source) && source == page))
                Add(target.ToString(), "no return link");
        }
    }, stopsAtLimit: true);
}
