using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Reads the links that a full audit has collected and lists the pages of one site as a single finding.</summary>
public abstract class LinkGraphCheckBase : AuditCheckBase
{
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;

    protected sealed override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        if (ctx.Http is not AuditClient { Cache: var cache } || cache.Pages.Signals.Graph is not { } graph || ctx.Page is not { } root)
            return CheckResult.NotApplicable("Links between pages are known only after an audit of the whole site");
        var pages = graph.Pages(root.Id, ctx.SiteDomain).ToArray();
        if (!pages.Any(p => !p.Home)) return CheckResult.NotApplicable("The site has no pages besides the home page");
        if (!graph.Navigable(root.Id))
            return CheckResult.Skip("The home page has no links to audited pages in its HTML");
        var result = await Violations.CollectAsync(found =>
        {
            foreach (var page in pages.Where(p => !p.Home && cache.Pages.Signals.State(p.Url) == PageState.Indexable)
                         .OrderBy(p => p.Depth ?? int.MaxValue).ThenBy(p => p.Url, StringComparer.Ordinal))
                Inspect(page, found);
            return Task.CompletedTask;
        });
        return graph.Incomplete && result.Status == AuditStatus.Failed
            ? CheckResult.Skip("The site has too many internal addresses to read all links") : result;
    }

    private protected abstract void Inspect(LinkGraph.Page page, Violations found);
}
