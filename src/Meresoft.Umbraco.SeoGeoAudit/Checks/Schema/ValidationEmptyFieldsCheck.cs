using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Finds empty values on JSON-LD nodes.</summary>
public sealed class ValidationEmptyFieldsCheck : AuditCheckBase
{
    public override string Id => "schema.validation.empty-fields";
    public override string Title => "Empty schema fields";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Finds empty values on JSON-LD nodes";
    public override string Recommendation => "Populate empty values or omit optional fields";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        foreach (var node in await SchemaExtractor.NodesAsync(ctx, ct))
        {
            var fields = SchemaValidator.ValidateEmpty(node);
            if (fields.Count > 0)
                return CheckResult.Fail("{0} schema on {1} has empty fields: {2}", node.Type, ctx.Url, string.Join(", ", fields));
        }
        return CheckResult.Pass();
    }
}
