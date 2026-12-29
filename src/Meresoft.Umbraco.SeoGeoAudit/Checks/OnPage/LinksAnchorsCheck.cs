using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Flags short or generic anchor text.</summary>
public sealed class LinksAnchorsCheck : AuditCheckBase
{
    public override string Id => "onpage.links.anchors";
    public override string Title => "Descriptive internal links";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Flags short or generic anchor text";
    public override string Recommendation => "Use specific anchor text describing the destination";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        string[] generic = ["click here", "read more", "here", "this", "link", "more"];
        foreach (var link in OnPageHelpers.GetInternalLinks(document, ctx.Url))
        {
            if (link.text.Length < 3 || generic.Contains(link.text, StringComparer.OrdinalIgnoreCase))
                found.Add(link.href, link.text.Length == 0 ? "no text" : $"\"{link.text}\"", "Poor anchor text '{0}' on {1}", link.text, ctx.Url);
        }
    });
}
