using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Looks for at least one absolute URL in a sameAs array.</summary>
public sealed class SameasCheck : AuditCheckBase
{
    public override string Id => "schema.sameas";
    public override string Title => "Identity links";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Looks for at least one absolute URL in a sameAs array";
    public override string Recommendation => "Add a sameAs array with a verified profile URL";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        foreach (var node in await SchemaExtractor.NodesAsync(ctx, ct))
        {
            if (!node.Json.TryGetProperty("sameAs", out var links) || links.ValueKind != JsonValueKind.Array)
                continue;

            if (links.EnumerateArray().Any(link => link.ValueKind == JsonValueKind.String &&
                Uri.TryCreate(link.GetString(), UriKind.Absolute, out var url) && url.Scheme is "http" or "https"))
                return CheckResult.Pass();
        }
        return CheckResult.Fail("No sameAs links found on {0}", ctx.Url);
    }
}
