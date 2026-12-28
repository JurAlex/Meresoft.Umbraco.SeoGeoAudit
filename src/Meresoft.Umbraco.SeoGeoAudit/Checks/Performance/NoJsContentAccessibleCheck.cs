using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Checks for at least 200 characters of main content on pages with an application mount.</summary>
public sealed class NoJsContentAccessibleCheck : AuditCheckBase
{
    public override string Id => "perf.no-js.content-accessible";
    public override string Title => "Content without JavaScript";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for at least 200 characters of main content on pages with an application mount";
    public override string Recommendation => "Render the main content on the server or pre-render the page";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        foreach (var element in document.QuerySelectorAll("script, noscript"))
            element.Remove();

        var mount = document.QuerySelector("#app, #root, #__next, #__nuxt, #svelte, app-root, [ng-app], [data-reactroot], [data-v-app]");
        var main = ContentHelpers.Main(document);
        return mount is not null && ContentHelpers.ReadText(main).Length < 200
            ? CheckResult.Fail("Main content not accessible without JavaScript on {0}", ctx.Url)
            : CheckResult.Pass();
    }
}
