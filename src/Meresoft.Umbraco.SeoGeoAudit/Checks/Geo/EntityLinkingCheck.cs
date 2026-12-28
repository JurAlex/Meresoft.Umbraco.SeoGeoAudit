using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using System.Text.Json;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Counts distinct organization profiles on recognized external sites.</summary>
public sealed class EntityLinkingCheck : AuditCheckBase
{
    public override string Id => "geo.entity.linking";
    public override string Title => "Organization identity links";
    public override AuditCategory Category => AuditCategory.Geo;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Counts distinct organization profiles on recognized external sites";
    public override string Recommendation => "Link to at least two official profiles using Organization.sameAs";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        string[] domains =
        [
            "wikipedia.org", "wikidata.org", "crunchbase.com", "linkedin.com", "bloomberg.com",
            "facebook.com", "instagram.com", "youtube.com", "twitter.com", "x.com", "tiktok.com",
            "threads.net", "vk.com", "t.me", "pinterest.com", "github.com"
        ];
        var profiles = new HashSet<Uri>();
        foreach (var node in await SchemaExtractor.NodesAsync(ctx, ct))
        {
            if (!node.Type.Equals("Organization", StringComparison.OrdinalIgnoreCase) ||
                !node.Json.TryGetProperty("sameAs", out var sameAs))
                continue;

            IEnumerable<JsonElement> links = sameAs.ValueKind == JsonValueKind.Array ? sameAs.EnumerateArray() : [sameAs];
            foreach (var link in links)
            {
                if (link.ValueKind == JsonValueKind.String && Uri.TryCreate(link.GetString(), UriKind.Absolute, out var url)
                    && url.Scheme is "http" or "https" && domains.Any(domain => GeoHelpers.MatchesHost(url.Host, domain)))
                    profiles.Add(url);
            }
        }
        return profiles.Count >= 2 ? CheckResult.Pass() : CheckResult.Fail("Only {0} sameAs links found (expected >= 2)", profiles.Count);
    }
}
