using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Checks contact and location pages for LocalBusiness data.</summary>
public sealed class LocalbusinessCheck : AuditCheckBase
{
    public override string Id => "schema.localbusiness";
    public override string Title => "Local business markup";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks contact and location pages for LocalBusiness data";
    public override string Recommendation => "Add LocalBusiness markup with name, address and telephone";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
        var (phones, addresses, _) = ContentHelpers.DetectNapMentions(
            ContentHelpers.ReadText(document.Body!, includeContactRegions: true));
        if (!SchemaExtractor.MatchesAlias(ctx, "contact", "location", "branch") &&
            phones.Count == 0 && addresses.Count == 0 &&
            !SchemaExtractor.PropertyNames(ctx).Any(p => p.ToLowerInvariant() is "phone" or "telephone" or "address") &&
            document.QuerySelector("address, a[href^='tel:' i], [itemprop='telephone' i], [itemprop='address' i]") is null)
            return CheckResult.Skip("No local contact information detected");

        return SchemaExtractor.HasType(SchemaExtractor.Extract(document, ct).SelectMany(SchemaExtractor.Flatten), "LocalBusiness")
            ? CheckResult.Pass() : CheckResult.Fail("LocalBusiness schema missing on {0}", ctx.Url);
    }
}
