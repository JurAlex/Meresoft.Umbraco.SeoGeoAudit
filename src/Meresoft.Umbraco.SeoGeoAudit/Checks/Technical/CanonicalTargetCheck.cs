using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Requires the canonical URL to lead to an indexable page.</summary>
public sealed class CanonicalTargetCheck : AuditCheckBase
{
    public override string Id => "tech.canonical.target";
    public override string Title => "Canonical target";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Requires the canonical URL to open directly and to be indexable";
    public override string Recommendation => "Point the canonical link to a working, indexable page";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync(ctx.Url, ct);
        response.EnsureSuccessStatusCode();
        using var document = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));
        if (CanonicalTarget.Find(document, new Uri(ctx.Url)) is not { } target)
            return CheckResult.NotApplicable("The page has no single canonical URL on the same site");
        // The page has just opened. Its own noindex belongs to the noindex check.
        return RunScope.WithoutFragment(target) == RunScope.WithoutFragment(response.RequestMessage?.RequestUri ?? new Uri(ctx.Url))
            ? CheckResult.Pass()
            : await CanonicalTarget.JudgeAsync(ctx, target, ct);
    }
}
