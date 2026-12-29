using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Looks for FAQ markup or a visible question section.</summary>
public sealed class FaqBlockCheck : AuditCheckBase
{
    public override string Id => "content.faq.block";
    public override string Title => "Frequently asked questions";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Looks for FAQ markup or a visible question section";
    public override string Recommendation => "Add an FAQ section with relevant questions and answers";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        var found = ContentHelpers.HasFaqSchema(document)
            || document.QuerySelectorAll("details summary").Any(s => ContentHelpers.IsQuestion(s.TextContent))
            || document.QuerySelectorAll("section h1, section h2, section h3, section h4, section h5, section h6").Any(h =>
                h.TextContent.Contains("FAQ", StringComparison.OrdinalIgnoreCase) ||
                h.TextContent.Contains("Frequently asked questions", StringComparison.OrdinalIgnoreCase));
        return found ? CheckResult.Pass() : CheckResult.Fail("No FAQ block detected on {0}", ctx.Url);
    }
}
