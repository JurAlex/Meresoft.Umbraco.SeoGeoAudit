using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Checks FAQ sections for FAQPage structured data.</summary>
public sealed class FaqpageCheck : AuditCheckBase
{
    public override string Id => "schema.faqpage";
    public override string Title => "FAQ markup";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks FAQ sections for FAQPage structured data";
    public override string Recommendation => "Describe the visible questions and answers in a FAQPage node";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
        var hasFaq = document.QuerySelectorAll("details summary").Any(s => ContentHelpers.IsQuestion(s.TextContent))
            || document.QuerySelectorAll("section h1, section h2, section h3, section h4, section h5, section h6")
                .Any(h => h.TextContent.Contains("FAQ", StringComparison.OrdinalIgnoreCase) ||
                          h.TextContent.Contains("Frequently asked questions", StringComparison.OrdinalIgnoreCase))
            || document.QuerySelector(".faq, #faq, [itemtype$='FAQPage' i]") is not null;
        if (!hasFaq && !ContentHelpers.HasFaqSchema(document))
            return CheckResult.Skip("No FAQ block detected");

        return SchemaExtractor.HasType(SchemaExtractor.Extract(document, ct).SelectMany(SchemaExtractor.Flatten), "FAQPage")
            ? CheckResult.Pass() : CheckResult.Fail("FAQPage schema missing on {0}", ctx.Url);
    }
}
