using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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
    public override string Description => "Detects links and images on the same host that do not open";
    public override string Recommendation => "Correct or remove the listed addresses";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync(ctx.Url, ct);
        response.EnsureSuccessStatusCode();
        using var document = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));

        // Outside an audit run there is nothing to share.
        using var pages = ctx.Http is AuditClient ? null : new PageContentCache(ctx.Http);
        using var own = pages == null ? null : new LinkProbes(pages);
        var probes = own ?? ((AuditClient)ctx.Http).Cache.Links;
        if (own != null && ctx.Services.GetService<IOptions<SeoGeoAuditOptions>>() is { } options)
            own.Budget = options.Value.Engine;
        var addresses = Addresses(ctx, document, response.RequestMessage?.RequestUri ?? new Uri(ctx.Url), probes, ct, out var total);
        string? incomplete = null;
        var late = probes.Start();
        var links = new LinkProbes.Link?[addresses.Length];
        var reported = false;
        var result = await Violations.CollectAsync(async found =>
        {
            await Parallel.ForEachAsync(Enumerable.Range(0, addresses.Length),
                new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
                async (i, token) => links[i] = await probes.OpenAsync(addresses[i], ctx.Culture, late, token));
            var unknown = total - addresses.Length + links.Count(link => link?.State == LinkProbes.State.Unknown);
            if (unknown > 0) found.IncompleteReason = incomplete = $"{unknown} of {total} internal addresses could not be checked";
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
        if (incomplete != null) return CheckResult.Skip(incomplete);
        return reported ? CheckResult.NotApplicable("The broken links lead to audited pages that report their own status") : result;
    }

    internal static Uri[] Addresses(AuditContext ctx, IHtmlDocument document, Uri page, bool external = false)
    {
        var origin = Uri.TryCreate(page, document.QuerySelector("base[href]")?.GetAttribute("href"), out var root) ? root : page;
        var found = new List<string>();
        foreach (var element in document.QuerySelectorAll(external ? "a[href]" : "a[href],img[src]"))
            if (Uri.TryCreate(origin, element.GetAttribute(element.LocalName == "a" ? "href" : "src"), out var address) &&
                address.Scheme is "http" or "https" && (external ? address.Host != page.Host
                    : address.Authority == page.Authority && !TechnicalHelpers.IsExcluded(ctx, address)))
                found.Add(RunScope.WithoutFragment(address));
        return [.. found.Distinct(StringComparer.Ordinal).Where(url => url != RunScope.WithoutFragment(page)).Select(url => new Uri(url))];
    }

    private static Uri[] Addresses(AuditContext ctx, IHtmlDocument document, Uri page, LinkProbes probes, CancellationToken ct, out int total)
    {
        var origin = Uri.TryCreate(page, document.QuerySelector("base[href]")?.GetAttribute("href"), out var root) ? root : page;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var selected = new List<Uri>();
        var self = RunScope.WithoutFragment(page);
        int links = 0, images = 0;
        foreach (var element in document.QuerySelectorAll("a[href],img[src]"))
        {
            ct.ThrowIfCancellationRequested();
            var image = element.LocalName == "img";
            if (!Uri.TryCreate(origin, element.GetAttribute(image ? "src" : "href"), out var address) ||
                address.Scheme is not ("http" or "https") || address.Authority != page.Authority || TechnicalHelpers.IsExcluded(ctx, address))
                continue;
            var url = RunScope.WithoutFragment(address);
            if (url == self || !seen.Add(url)) continue;
            if (image ? ++images > probes.Budget.MaxImagesPerPage : ++links > probes.Budget.MaxLinksPerPage) continue;
            var target = new Uri(url);
            if (probes.Reserve(target)) selected.Add(target);
        }
        total = seen.Count;
        return [.. selected];
    }
}
