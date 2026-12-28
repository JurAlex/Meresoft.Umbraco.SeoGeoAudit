using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks pages of at least 500 words for external references.</summary>
public sealed class CitationsCheck : AuditCheckBase
{
    public override string Id => "content.citations";
    public override string Title => "External citations";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Checks pages of at least 500 words for external references";
    public override string Recommendation => "Link to relevant external sources";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        if (ContentHelpers.CountWords(html) < 500)
            return CheckResult.Skip("Fewer than 500 words");

        using var document = TechnicalHelpers.ParseHtml(html);
        var page = new Uri(ctx.Url);
        var external = document.QuerySelectorAll("a[href]").Any(a =>
            Uri.TryCreate(a.GetAttribute("href"), UriKind.Absolute, out var target) &&
            target.Scheme is "http" or "https" && target.Host != page.Host);
        return external ? CheckResult.Pass() : CheckResult.Fail("No external citations on {0}", ctx.Url);
    }
}
