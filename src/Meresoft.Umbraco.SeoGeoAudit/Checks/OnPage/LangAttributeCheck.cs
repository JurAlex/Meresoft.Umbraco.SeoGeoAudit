using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.PublishedCache;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Compares the HTML language prefix with the page culture.</summary>
public sealed class LangAttributeCheck : AuditCheckBase
{
    public override string Id => "onpage.lang.attribute";
    public override string Title => "Page language";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Compares the HTML language prefix with the page culture";
    public override string Recommendation => "Set the html lang attribute to the page language";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var lang = document.DocumentElement?.GetAttribute("lang")?.Trim() ?? string.Empty;
        var prefix = lang.Split('-')[0];
        if (prefix.Length == 0) return CheckResult.Fail("Missing or invalid html lang attribute");

        // Invariant Umbraco content has an empty culture key. Keep it intact for routing and history.
        var culture = string.IsNullOrWhiteSpace(ctx.Culture)
            ? ctx.Services.GetService<IDefaultCultureAccessor>()?.DefaultCulture
            : ctx.Culture;
        if (string.IsNullOrWhiteSpace(culture))
            return CheckResult.Skip("No page or default site language is available.");

        return prefix.Equals(culture.Trim().Split('-')[0], StringComparison.OrdinalIgnoreCase)
            ? CheckResult.Pass() : CheckResult.Fail("html lang='{0}' does not match culture '{1}'", lang, culture);
    }
}
