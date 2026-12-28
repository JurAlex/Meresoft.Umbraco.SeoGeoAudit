using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Detects site-wide blocks for known AI crawlers.</summary>
public sealed class RobotsAiCrawlersCheck : AuditCheckBase
{
    public override string Id => "tech.robots.ai-crawlers";
    public override string Title => "AI crawler access";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Detects site-wide blocks for known AI crawlers";
    public override string Recommendation => "Review root disallow rules for the named bot and wildcard groups";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        string[] known = ["GPTBot", "ClaudeBot", "PerplexityBot", "Google-Extended", "CCBot", "Bytespider"];
        var agents = new List<string>();
        var blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasRules = false;
        foreach (var line in await TechnicalHelpers.RobotsLinesAsync(ctx, ct))
        {
            var parts = line.Split('#', 2)[0].Split(':', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2)
                continue;

            if (parts[0].Equals("User-agent", StringComparison.OrdinalIgnoreCase))
            {
                if (hasRules)
                    agents.Clear();
                agents.Add(parts[1]);
                hasRules = false;
            }
            else
            {
                hasRules = true;
                if (parts[0].Equals("Disallow", StringComparison.OrdinalIgnoreCase) && parts[1] == "/")
                    blocked.UnionWith(agents);
            }
        }

        var bot = known.FirstOrDefault(name => blocked.Contains("*") || blocked.Contains(name));
        return bot is null ? CheckResult.Pass() : CheckResult.Fail("AI crawler '{0}' is blocked by robots.txt", bot);
    }
}
