using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Detects unresolved templates and literal document property aliases.</summary>
public sealed class GenerationFromPropertiesCheck : AuditCheckBase
{
    public override string Id => "schema.generation.from-properties";
    public override string Title => "Schema property values";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects unresolved templates and literal document property aliases";
    public override string Recommendation => "Render actual property values in structured data";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var aliases = SchemaExtractor.PropertyNames(ctx).ToHashSet(StringComparer.Ordinal);
        foreach (var block in await SchemaExtractor.ExtractAsync(ctx, ct))
        {
            if (block.Raw.Contains("{{", StringComparison.Ordinal) ||
                (block.Parsed is { } root && ContainsAlias(root)))
                return CheckResult.Fail("Schema likely hardcoded in view rather than from properties on {0}", ctx.Url);
        }
        return CheckResult.Pass();

        bool ContainsAlias(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.String => aliases.Contains(element.GetString()!),
            JsonValueKind.Array => element.EnumerateArray().Any(ContainsAlias),
            JsonValueKind.Object => element.EnumerateObject().Any(p => ContainsAlias(p.Value)),
            _ => false
        };
    }
}
