using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Counts published pages without a template outside excluded document types.</summary>
public sealed class DoctypeNoTemplateCheck : AuditCheckBase
{
    public override string Id => "umbraco.doctype.no-template";
    public override string Title => "Published pages without templates";
    public override AuditCategory Category => AuditCategory.Umbraco;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Counts published pages without a template outside excluded document types";
    public override string Recommendation => "Assign a template or exclude intentionally headless document types";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var excluded = UmbracoHelpers.Scope(ctx.Services).ExcludeDocumentTypes;
        var count = 0;
        await foreach (var node in UmbracoHelpers.ContentAsync(ctx.Services, ct))
        {
            if (node.Published && node.PublishTemplateId is null && node.TemplateId is null &&
                !excluded.Contains(node.ContentType.Alias, StringComparer.OrdinalIgnoreCase))
                count++;
        }
        return count > 5 ? CheckResult.Fail("{0} published nodes have no template assigned", count) : CheckResult.Pass();
    }
}
