using System.Text.RegularExpressions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks each nonempty line for a comment or supported directive.</summary>
public sealed class RobotsValidCheck : AuditCheckBase
{
    public override string Id => "tech.robots.valid";
    public override string Title => "robots.txt syntax";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks each nonempty line for a comment or supported directive";
    public override string Recommendation => "Correct the first invalid directive and provide a value";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var lines = await TechnicalHelpers.RobotsLinesAsync(ctx, ct);
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            if (!SafeRegex.IsMatch(line, @"^(User-agent|Disallow|Allow|Sitemap|Crawl-delay|Host):\s*.+$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return CheckResult.Fail("Invalid robots.txt line {0}: '{1}'", i + 1, line);
        }
        return CheckResult.Pass();
    }
}
