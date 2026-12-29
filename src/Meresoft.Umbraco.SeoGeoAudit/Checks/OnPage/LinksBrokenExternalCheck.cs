using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Finds links to pages of other sites that no longer exist. It is off until the owner allows such requests.</summary>
public sealed class LinksBrokenExternalCheck : AuditCheckBase
{
    public override string Id => "onpage.links.broken-external";
    public override string Title => "Broken external links";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override string Description => "Detects links to pages of other sites that no longer exist";
    public override string Recommendation => "Correct or remove the listed addresses";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        if (!UmbracoHelpers.Scope(ctx.Services).CheckExternalLinks)
            return CheckResult.NotApplicable("External links are not checked. Turn on Scope.CheckExternalLinks to request them");
        using var response = await ctx.Http.GetAsync(ctx.Url, ct);
        response.EnsureSuccessStatusCode();
        using var document = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));
        var addresses = LinksBrokenInternalCheck.Addresses(ctx, document, response.RequestMessage?.RequestUri ?? new Uri(ctx.Url), true);
        if (addresses.Length == 0) return CheckResult.NotApplicable("The page has no external links");

        using var probes = new LinkProbes.Shared(ctx);
        var late = probes.Links.Start();
        var links = new LinkProbes.Link?[addresses.Length];
        var result = await Violations.CollectAsync(async found =>
        {
            await Parallel.ForEachAsync(Enumerable.Range(0, addresses.Length),
                new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
                async (i, token) => links[i] = await probes.Links.OpenExternalAsync(addresses[i], ctx.Culture, late, token));
            for (var i = 0; i < addresses.Length; i++)
                if (links[i] is { State: LinkProbes.State.Broken } link)
                    found.Add(addresses[i].AbsoluteUri, link.Problem, "Broken external link {0} on {1}: {2}", addresses[i].AbsoluteUri, ctx.Url, link.Problem!);
        });
        return result.Status == AuditStatus.Passed && links.All(link => link!.State == LinkProbes.State.Unknown)
            ? CheckResult.Skip("The other sites did not give a clear answer") : result;
    }
}
