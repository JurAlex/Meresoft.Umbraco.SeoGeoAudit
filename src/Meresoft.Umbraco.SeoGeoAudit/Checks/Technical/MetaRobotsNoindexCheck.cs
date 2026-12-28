using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Detects noindex in robots metadata and response headers.</summary>
public sealed class MetaRobotsNoindexCheck : AuditCheckBase
{
    public override string Id => "tech.meta-robots.noindex";
    public override string Title => "Public page indexability";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects noindex in robots metadata and response headers";
    public override string Recommendation => "Remove noindex directives from pages intended for indexing";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        if (TechnicalHelpers.IsExcluded(ctx, new Uri(ctx.Url)))
            return CheckResult.Skip("URL excluded by audit scope");

        using var response = await ctx.Http.GetAsync(ctx.Url, ct);
        response.EnsureSuccessStatusCode();
        using var document = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));
        var blocked = response.Headers.TryGetValues("X-Robots-Tag", out var tags) &&
            tags.Any(value => value.Contains("noindex", StringComparison.OrdinalIgnoreCase));
        return blocked || TechnicalHelpers.HasNoindex(document)
            ? CheckResult.Fail("public page {0} has noindex", ctx.Url)
            : CheckResult.Pass();
    }
}
