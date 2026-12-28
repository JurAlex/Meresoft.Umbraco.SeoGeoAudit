using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Services;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks that every site culture has an assigned domain.</summary>
public sealed class DomainsMultisiteCheck : AuditCheckBase
{
    public override string Id => "tech.domains.multisite";
    public override string Title => "Culture domain assignments";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks that every site culture has an assigned domain";
    public override string Recommendation => "Assign a domain to each site culture in Umbraco";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var (rootId, cultures) = await TechnicalHelpers.SiteAsync(ctx);
        if (cultures.Length < 2)
            return CheckResult.Skip("Single-culture site");

        ct.ThrowIfCancellationRequested();
        var domains = await ctx.Services.GetRequiredService<IDomainService>().GetAllAsync(false);
        var assigned = domains.Where(d => rootId is null || d.RootContentId == rootId)
            .Select(d => d.LanguageIsoCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = cultures.FirstOrDefault(c => !assigned.Contains(c));
        return missing is null ? CheckResult.Pass() : CheckResult.Fail("culture {0} has no assigned domain", missing);
    }
}
