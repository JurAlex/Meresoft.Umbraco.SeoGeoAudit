using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Detects insecure resource references on HTTPS pages.</summary>
public sealed class HttpsMixedContentCheck : AuditCheckBase
{
    public override string Id => "tech.https.mixed-content";
    public override string Title => "HTTPS mixed content";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects insecure resource references on HTTPS pages";
    public override string Recommendation => "Load all resources over HTTPS";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        if (new Uri(ctx.Url).Scheme != "https")
            return CheckResult.Skip("Page is not HTTPS");

        return await Violations.CollectAsync(async found =>
        {
            using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
            foreach (var element in document.QuerySelectorAll("img[src], script[src], link[href], iframe[src]"))
            {
                var url = element.GetAttribute(element.LocalName == "link" ? "href" : "src");
                if (url?.TrimStart().StartsWith("http://", StringComparison.OrdinalIgnoreCase) == true)
                    found.Add(url, element.LocalName, "mixed content on {0}: {1}", ctx.Url, url);
            }
        });
    }
}
