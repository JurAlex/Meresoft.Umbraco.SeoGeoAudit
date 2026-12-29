using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Checks sections and link destinations in llms.txt.</summary>
public sealed class LlmsTxtValidCheck : AuditCheckBase
{
    public override string Id => "geo.llms-txt.valid";
    public override string Title => "llms.txt structure";
    public override AuditCategory Category => AuditCategory.Geo;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Checks sections and link destinations in llms.txt";
    public override string Recommendation => "Use Markdown headings and absolute or root-relative links";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync($"{ctx.SiteDomain}/llms.txt", ct);
        if (response.StatusCode != System.Net.HttpStatusCode.OK)
            return CheckResult.Skip("llms.txt unavailable");

        var sections = GeoHelpers.ParseLlmsTxt(await response.Content.ReadAsStringAsync(ct), ct);
        if (!sections.Any(section => section.Links.Count > 0))
            return CheckResult.Fail("llms.txt invalid: {0}", "expected a section with at least one link");

        foreach (var link in sections.SelectMany(section => section.Links))
        {
            if (link.StartsWith('/') && !link.StartsWith("//", StringComparison.Ordinal) &&
                !link.Contains('\\') && Uri.TryCreate(link, UriKind.Relative, out _))
                continue;

            if (!Uri.TryCreate(link, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
                return CheckResult.Fail("llms.txt invalid: {0}", $"invalid link '{link}'");
        }
        return CheckResult.Pass();
    }
}
