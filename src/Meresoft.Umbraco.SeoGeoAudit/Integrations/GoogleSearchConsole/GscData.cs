namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.GoogleSearchConsole;

/// <summary>Search performance for an exact page URL during an inclusive date range.</summary>
public sealed record GscData(int Impressions, int Clicks, decimal Ctr, decimal Position);
