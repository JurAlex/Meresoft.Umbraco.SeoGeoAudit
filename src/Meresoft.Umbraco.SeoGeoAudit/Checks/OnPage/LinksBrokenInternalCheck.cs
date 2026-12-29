using AngleSharp.Html.Dom;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Finds same-host links and images that answer with an error.</summary>
public sealed class LinksBrokenInternalCheck : AuditCheckBase
{
    public override string Id => "onpage.links.broken-internal";
    public override string Title => "Broken internal links";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects links and images on the same host that do not open";
    public override string Recommendation => "Correct or remove the listed addresses";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync(ctx.Url, ct);
        response.EnsureSuccessStatusCode();
        using var document = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));
        var addresses = Addresses(ctx, document, response.RequestMessage?.RequestUri ?? new Uri(ctx.Url));

        // Outside an audit run there is nothing to share.
        using var pages = ctx.Http is AuditClient ? null : new PageContentCache(ctx.Http);
        using var own = pages == null ? null : new LinkProbes(pages);
        var probes = own ?? ((AuditClient)ctx.Http).Cache.Links;
        var late = probes.Start();
        var links = new LinkProbes.Link?[addresses.Length];
        var reported = false;
        var result = await Violations.CollectAsync(async found =>
        {
            await Parallel.ForEachAsync(Enumerable.Range(0, addresses.Length),
                new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
                async (i, token) => links[i] = await probes.OpenAsync(addresses[i], ctx.Culture, late, token));
            for (var i = 0; i < addresses.Length; i++)
            {
                if (links[i] is not { State: LinkProbes.State.Broken } link) continue;
                if (await RunScope.ReportsFailureAsync(ctx, addresses[i], ct) || await RunScope.ReportsFailureAsync(ctx, link.Final, ct))
                    reported = true;
                else
                    found.Add(addresses[i].AbsoluteUri, link.Problem, "Broken link {0} on {1}: {2}", addresses[i].AbsoluteUri, ctx.Url, link.Problem!);
            }
        });
        if (result.Status != AuditStatus.Passed) return result;
        var unknown = links.Count(link => link!.State == LinkProbes.State.Unknown);
        if (unknown > 0) return CheckResult.Skip($"{unknown} of {addresses.Length} internal addresses could not be checked");
        return reported ? CheckResult.NotApplicable("The broken links lead to audited pages that report their own status") : result;
    }

    private static Uri[] Addresses(AuditContext ctx, IHtmlDocument document, Uri page)
    {
        var origin = Uri.TryCreate(page, document.QuerySelector("base[href]")?.GetAttribute("href"), out var root) ? root : page;
        var found = new List<string>();
        foreach (var element in document.QuerySelectorAll("a[href],img[src]"))
            if (Uri.TryCreate(origin, element.GetAttribute(element.LocalName == "a" ? "href" : "src"), out var address) &&
                address.Scheme is "http" or "https" && address.Authority == page.Authority && !TechnicalHelpers.IsExcluded(ctx, address))
                found.Add(RunScope.WithoutFragment(address));
        return [.. found.Distinct(StringComparer.Ordinal).Where(url => url != RunScope.WithoutFragment(page)).Select(url => new Uri(url))];
    }
}
