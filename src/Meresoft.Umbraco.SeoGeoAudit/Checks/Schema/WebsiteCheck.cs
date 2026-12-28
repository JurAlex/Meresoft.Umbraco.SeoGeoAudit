using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Checks for a WebSite node in JSON-LD.</summary>
public sealed class WebsiteCheck : AuditCheckBase
{
    public override string Id => "schema.website";
    public override string Title => "WebSite markup";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for a WebSite node in JSON-LD";
    public override string Recommendation => "Add WebSite structured data";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        return SchemaExtractor.HasType(await SchemaExtractor.NodesAsync(ctx, ct), "WebSite")
            ? CheckResult.Pass() : CheckResult.Fail("WebSite schema not found on {0}", ctx.Url);
    }
}
