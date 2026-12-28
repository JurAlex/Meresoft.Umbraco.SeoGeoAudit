using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks whether the latest publication or update is over twelve months old.</summary>
public sealed class FreshnessCheck : AuditCheckBase
{
    public override string Id => "content.freshness";
    public override string Title => "Content freshness";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks whether the latest publication or update is over twelve months old";
    public override string Recommendation => "Review outdated information and record the revision date";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        var (pub, upd) = ContentHelpers.ExtractDates(document);
        var latest = pub > upd ? pub : upd ?? pub;
        if (latest is not { } date)
            return CheckResult.Skip("No publication or modification date");

        var now = DateTime.UtcNow;
        var months = (now.Year - date.Year) * 12 + now.Month - date.Month;
        if (date.AddMonths(months) > now)
            months--;
        return date < now.AddMonths(-12)
            ? CheckResult.Fail("Content last updated {0} ({1} months ago)", date.ToString("yyyy-MM-dd"), months)
            : CheckResult.Pass();
    }
}
