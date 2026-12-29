using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Finds other sitemap pages sharing at least two title keywords.</summary>
public sealed class TopicDepthCheck : AuditCheckBase
{
    public override string Id => "geo.topic-depth";
    public override string Title => "Topic depth";
    public override AuditCategory Category => AuditCategory.Geo;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Finds other sitemap pages sharing at least two title keywords";
    public override string Recommendation => "Develop at least three related pages with descriptive titles";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var title = OnPageHelpers.GetTitle(document);
        if (title.Length == 0) return CheckResult.NotApplicable("No title on the page");
        var keywords = ContentHelpers.Words(title).Where(w => w.Length >= 2).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var page = new Uri(ctx.Url);
        var count = keywords.Count < 2 ? 0 : (await DuplicateContentIndex.GetAsync(ctx, ct)).Related(page, keywords);
        if (count >= 3) return CheckResult.Pass();
        return CheckResult.Fail("Topic depth: only {0} related pages found for '{1}'", count, title);
    }
}
