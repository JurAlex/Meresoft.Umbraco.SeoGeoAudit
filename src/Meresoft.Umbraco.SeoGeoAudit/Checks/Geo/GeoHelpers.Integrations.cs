using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Supplies generative search metrics, or null when the report is unavailable.</summary>
public interface IGeoSearchReport
{
    Task<(long BrandMentions, long Impressions)?> GetGenerativeAiReportAsync(string siteUrl, CancellationToken ct);
}

/// <summary>Reads the business profile associated with a site.</summary>
public interface IGeoBusinessProfile
{
    Task<(string Name, string Phone, string Address)?> GetProfileAsync(string siteUrl, CancellationToken ct);
}

public static partial class GeoHelpers
{
    internal static SeoGeoAuditOptions.IntegrationsOptions Integrations(AuditContext ctx) =>
        ctx.Services.GetService<IOptions<SeoGeoAuditOptions>>()?.Value.Integrations ?? new();
}
