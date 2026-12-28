using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks for an Open Graph title, description and image.</summary>
public sealed class OgTagsCheck : AuditCheckBase
{
    public override string Id => "onpage.og.tags";
    public override string Title => "Open Graph metadata";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks for an Open Graph title, description and image";
    public override string Recommendation => "Populate the missing Open Graph properties";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        string[] required = ["og:title", "og:description", "og:image"];
        var missing = required.Where(tag => !document.QuerySelectorAll($"meta[property='{tag}' i]")
            .Any(meta => !string.IsNullOrWhiteSpace(meta.GetAttribute("content")))).ToList();
        return missing.Count == 0 ? CheckResult.Pass() : CheckResult.Fail("Missing Open Graph tag(s) on {0}: {1}", ctx.Url, string.Join(", ", missing));
    }
}
