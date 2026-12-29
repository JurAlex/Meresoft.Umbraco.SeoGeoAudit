using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks internal links for the nofollow relationship.</summary>
public sealed class LinksNofollowInternalCheck : AuditCheckBase
{
    public override string Id => "onpage.links.nofollow-internal";
    public override string Title => "Internal nofollow links";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks internal links for the nofollow relationship";
    public override string Recommendation => "Remove nofollow from internal links";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        foreach (var link in OnPageHelpers.GetInternalLinks(document, ctx.Url))
        {
            if (link.rel.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Contains("nofollow", StringComparer.OrdinalIgnoreCase))
                found.Add(link.href, null, "Internal link {0} on {1} has nofollow", link.href, ctx.Url);
        }
    });
}
