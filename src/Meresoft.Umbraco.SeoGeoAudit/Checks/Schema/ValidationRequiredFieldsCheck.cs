using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Checks required properties for recognized types.</summary>
public sealed class ValidationRequiredFieldsCheck : AuditCheckBase
{
    public override string Id => "schema.validation.required-fields";
    public override string Title => "Required schema fields";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks required properties for recognized types";
    public override string Recommendation => "Supply the listed properties";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        foreach (var node in await SchemaExtractor.NodesAsync(ctx, ct))
        {
            var fields = SchemaValidator.ValidateRequired(node);
            if (fields.Count > 0)
                return CheckResult.Fail("{0} schema on {1} missing required fields: {2}", node.Type, ctx.Url, string.Join(", ", fields));
        }
        return CheckResult.Pass();
    }
}
