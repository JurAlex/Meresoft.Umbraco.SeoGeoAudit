using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Compares five-word shingles with other sitemap pages.</summary>
public sealed class DuplicateCheck : AuditCheckBase
{
    public override string Id => "content.duplicate";
    public override string Title => "Duplicate content";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Compares five-word shingles with other sitemap pages";
    public override string Recommendation => "Consolidate overlapping pages or provide distinct content";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        var source = ContentHelpers.ComputeShingles(ContentHelpers.ExtractMainText(html));
        if (source.Count == 0)
            return CheckResult.Skip("Fewer than five words");

        var index = await DuplicateContentIndex.GetAsync(ctx, ct);
        return index.Similar(new Uri(ctx.Url), source, ct) is { } hit
            ? CheckResult.Fail("Content {0:P0} similar to {1}", hit.Score, hit.Url)
            : CheckResult.Pass();
    }
}
