using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.GoogleSearchConsole;

/// <summary>Optional Search Console queries for reporting and audits.</summary>
public interface IGscIntegration
{
    bool IsEnabled { get; }
    Task<IReadOnlyList<string>?> ListSitesAsync(CancellationToken ct);
    Task<GscData?> GetUrlDataAsync(string url, DateTime from, DateTime to, CancellationToken ct);
    Task<GscGenerativeData?> GetGenerativeAiReportAsync(string siteUrl, DateTime from, DateTime to, CancellationToken ct);
}

/// <summary>Gates Search Console requests on the integration setting.</summary>
public sealed class GscIntegration(IOptions<SeoGeoAuditOptions> options, GoogleSearchConsoleClient client)
    : IGscIntegration, IGeoSearchReport
{
    internal Task<object?> DailyAsync(string url, CancellationToken ct) => client.DailyAsync(url, ct);

    public bool IsEnabled => options.Value.Integrations.GoogleSearchConsole.Enabled;

    public async Task<IReadOnlyList<string>?> ListSitesAsync(CancellationToken ct) =>
        IsEnabled ? await client.ListSitesAsync(ct) : null;

    public async Task<GscData?> GetUrlDataAsync(string url, DateTime from, DateTime to, CancellationToken ct) =>
        IsEnabled ? await client.GetUrlDataAsync(url, from, to, ct) : null;

    public async Task<GscGenerativeData?> GetGenerativeAiReportAsync(
        string siteUrl, DateTime from, DateTime to, CancellationToken ct) =>
        IsEnabled ? await client.GetGenerativeAiReportAsync(siteUrl, from, to, ct) : null;

    async Task<(long BrandMentions, long Impressions)?> IGeoSearchReport.GetGenerativeAiReportAsync(
        string siteUrl, CancellationToken ct)
    {
        var end = DateTime.UtcNow.Date.AddDays(-1);
        var report = await GetGenerativeAiReportAsync(siteUrl, end.AddDays(-27), end, ct);
        return report is null ? null : (report.BrandMentions, report.Impressions);
    }
}
