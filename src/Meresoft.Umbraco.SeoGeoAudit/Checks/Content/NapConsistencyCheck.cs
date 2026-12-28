using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Looks for conflicting phone numbers or street addresses.</summary>
public sealed class NapConsistencyCheck : AuditCheckBase
{
    public override string Id => "content.nap-consistency";
    public override string Title => "Contact information consistency";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Looks for conflicting phone numbers or street addresses";
    public override string Recommendation => "Use consistent contact information throughout the page";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        var (phones, addresses, _) = ContentHelpers.DetectNapMentions(
            ContentHelpers.ReadText(document.Body!, includeContactRegions: true));
        return phones.Count > 1 || addresses.Count > 1
            ? CheckResult.Fail("Inconsistent NAP: {0} phones, {1} addresses found", phones.Count, addresses.Count) : CheckResult.Pass();
    }
}
