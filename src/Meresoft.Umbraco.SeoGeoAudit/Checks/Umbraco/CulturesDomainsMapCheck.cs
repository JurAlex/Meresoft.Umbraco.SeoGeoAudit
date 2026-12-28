using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Services;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Checks domain assignments for multilingual sites.</summary>
public sealed class CulturesDomainsMapCheck : AuditCheckBase
{
    public override string Id => "umbraco.cultures.domains-map";
    public override string Title => "Culture domain mapping";
    public override AuditCategory Category => AuditCategory.Umbraco;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks domain assignments for multilingual sites";
    public override string Recommendation => "Assign a domain to each site culture";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var (rootId, cultures) = await TechnicalHelpers.SiteAsync(ctx);
        if (cultures.Length < 2)
            return CheckResult.Skip("Single-culture site");

        ct.ThrowIfCancellationRequested();
        var domains = await ctx.Services.GetRequiredService<IDomainService>().GetAllAsync(true);
        var mapped = domains.Where(d => rootId is null || d.RootContentId == rootId)
            .Select(d => d.LanguageIsoCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = cultures.FirstOrDefault(c => !mapped.Contains(c));
        return missing is null ? CheckResult.Pass() : CheckResult.Fail("Culture {0} has no domain assigned", missing);
    }
}
