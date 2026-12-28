using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks for Twitter Card type, title and description.</summary>
public sealed class TwitterTagsCheck : AuditCheckBase
{
    public override string Id => "onpage.twitter.tags";
    public override string Title => "Twitter Card metadata";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks for Twitter Card type, title and description";
    public override string Recommendation => "Add the missing Twitter Card meta tags";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        string[] required = ["twitter:card", "twitter:title", "twitter:description"];
        var missing = required.Where(tag => document.QuerySelector($"meta[name='{tag}' i]") is null).ToList();
        return missing.Count == 0 ? CheckResult.Pass() : CheckResult.Fail("Missing Twitter Card tag(s) on {0}: {1}", ctx.Url, string.Join(", ", missing));
    }
}
