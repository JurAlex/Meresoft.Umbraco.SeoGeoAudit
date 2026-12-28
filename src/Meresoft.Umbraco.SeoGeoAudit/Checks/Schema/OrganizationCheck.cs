using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Checks for a Organization node in JSON-LD.</summary>
public sealed class OrganizationCheck : AuditCheckBase
{
    public override string Id => "schema.organization";
    public override string Title => "Organization markup";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for a Organization node in JSON-LD";
    public override string Recommendation => "Add Organization structured data";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        return SchemaExtractor.HasType(await SchemaExtractor.NodesAsync(ctx, ct), "Organization")
            ? CheckResult.Pass() : CheckResult.Fail("Organization schema not found on {0}", ctx.Url);
    }
}
