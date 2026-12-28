using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Checks that structured data uses JSON-LD.</summary>
public sealed class JsonldFormatCheck : AuditCheckBase
{
    public override string Id => "schema.jsonld.format";
    public override string Title => "JSON-LD format";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks that structured data uses JSON-LD";
    public override string Recommendation => "Publish structured data in a JSON-LD script";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        return (await SchemaExtractor.ExtractAsync(ctx, ct)).Count > 0
            ? CheckResult.Pass() : CheckResult.Fail("Page {0} uses non-JSON-LD structured data format", ctx.Url);
    }
}
