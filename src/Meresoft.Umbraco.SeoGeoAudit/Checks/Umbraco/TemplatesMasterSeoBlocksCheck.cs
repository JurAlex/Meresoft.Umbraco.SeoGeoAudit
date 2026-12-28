using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Services;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Checks layouts for viewport, charset, title and description blocks.</summary>
public sealed class TemplatesMasterSeoBlocksCheck : AuditCheckBase
{
    public override string Id => "umbraco.templates.master-seo-blocks";
    public override string Title => "Master template SEO blocks";
    public override AuditCategory Category => AuditCategory.Umbraco;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks layouts for viewport, charset, title and description blocks";
    public override string Recommendation => "Add the missing metadata block to the shared layout";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var service = ctx.Services.GetRequiredService<ITemplateService>();
        var templates = await service.GetAllAsync(Array.Empty<string>());
        foreach (var template in templates)
        {
            ct.ThrowIfCancellationRequested();
            if (!template.IsMasterTemplate && !template.Alias.Contains("master", StringComparison.OrdinalIgnoreCase)
                && !template.Alias.Contains("layout", StringComparison.OrdinalIgnoreCase))
                continue;

            using var document = TechnicalHelpers.ParseHtml(template.Content ?? string.Empty);
            var missing = document.QuerySelector("meta[name='viewport' i]") is null ? "viewport"
                : document.QuerySelector("meta[charset]") is null ? "charset"
                : string.IsNullOrWhiteSpace(document.QuerySelector("title")?.TextContent) ? "title"
                : string.IsNullOrWhiteSpace(document.QuerySelector("meta[name='description' i]")?.GetAttribute("content"))
                    ? "description" : null;
            if (missing is not null)
                return CheckResult.Fail("Master template {0} missing SEO block: {1}", template.Alias, missing);
        }
        return CheckResult.Pass();
    }
}
