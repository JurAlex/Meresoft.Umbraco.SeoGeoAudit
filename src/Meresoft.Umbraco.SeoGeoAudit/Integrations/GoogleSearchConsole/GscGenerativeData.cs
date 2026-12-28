namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.GoogleSearchConsole;

/// <summary>Generative search metrics and any citations supplied by Search Console.</summary>
public sealed record GscGenerativeData(int Impressions, int BrandMentions, List<string> Citations);
