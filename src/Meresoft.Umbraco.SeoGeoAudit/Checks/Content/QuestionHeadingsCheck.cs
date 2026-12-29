using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks pages with at least three headings for question-style subheadings.</summary>
public sealed class QuestionHeadingsCheck : AuditCheckBase
{
    public override string Id => "content.question-headings";
    public override string Title => "Question headings";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Checks pages with at least three headings for question-style subheadings";
    public override string Recommendation => "Phrase a relevant H2, H3 or H4 as a reader question";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        var headings = OnPageHelpers.GetHeadings(document);
        if (headings.Count < 3)
            return CheckResult.Skip("Fewer than three headings");

        return headings.Any(h => h.level is >= 2 and <= 4 && ContentHelpers.IsQuestion(h.text))
            ? CheckResult.Pass() : CheckResult.Fail("No question-style headings on {0}", ctx.Url);
    }
}
