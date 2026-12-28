using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Looks for breadcrumb navigation or a JSON-LD BreadcrumbList.</summary>
public sealed class BreadcrumbsCheck : AuditCheckBase
{
    public override string Id => "onpage.breadcrumbs";
    public override string Title => "Breadcrumb navigation";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Looks for breadcrumb navigation or a JSON-LD BreadcrumbList";
    public override string Recommendation => "Provide a labelled breadcrumb navigation element or BreadcrumbList structured data";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        if (document.QuerySelector("nav[aria-label='breadcrumb' i]") is not null)
            return CheckResult.Pass();

        foreach (var script in document.QuerySelectorAll("script[type='application/ld+json' i]"))
        {
            try
            {
                using var json = JsonDocument.Parse(script.TextContent);
                if (HasBreadcrumb(json.RootElement))
                    return CheckResult.Pass();
            }
            catch (JsonException)
            {
                // Other JSON-LD blocks may still contain valid breadcrumbs.
            }
        }
        return CheckResult.Fail("No breadcrumbs on {0}", ctx.Url);

        static bool HasBreadcrumb(JsonElement node) => node.ValueKind switch
        {
            JsonValueKind.Array => node.EnumerateArray().Any(HasBreadcrumb),
            JsonValueKind.Object => node.EnumerateObject().Any(p =>
                p.NameEquals("@type") ? IsBreadcrumbType(p.Value) : HasBreadcrumb(p.Value)),
            _ => false
        };

        static bool IsBreadcrumbType(JsonElement type) => type.ValueKind switch
        {
            JsonValueKind.Array => type.EnumerateArray().Any(IsBreadcrumbType),
            JsonValueKind.String => type.GetString() is "BreadcrumbList" or "https://schema.org/BreadcrumbList"
                or "http://schema.org/BreadcrumbList",
            _ => false
        };
    }
}
