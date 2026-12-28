using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks average paragraph length and list usage.</summary>
public sealed class ChunkabilityCheck : AuditCheckBase
{
    public override string Id => "content.chunkability";
    public override string Title => "Paragraph structure";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Checks average paragraph length and list usage";
    public override string Recommendation => "Split long paragraphs or organize related items into lists";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        var main = ContentHelpers.Main(document);
        var average = main.QuerySelectorAll("p").Select(p => p.TextContent.Trim().Length).DefaultIfEmpty().Average();
        return average <= 600 || main.QuerySelector("ul,ol") is not null
            ? CheckResult.Pass() : CheckResult.Fail("Content poorly structured for chunking on {0}", ctx.Url);
    }
}
