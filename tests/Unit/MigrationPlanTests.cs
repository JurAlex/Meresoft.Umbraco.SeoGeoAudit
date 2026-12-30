using Meresoft.Umbraco.SeoGeoAudit.Composer;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class MigrationPlanTests
{
    private const string Grant = "GrantAdministratorsAccess";

    [Fact]
    public void OnlyANewInstallationOpensTheSectionToAdministrators()
    {
        var transitions = AuditMigrationHandler.Plan().Transitions;
        string[] Steps(string state)
        {
            var steps = new List<string>();
            while (transitions[state] is { } next)
            {
                steps.Add(next.MigrationType.Name);
                state = next.TargetState;
            }
            return [.. steps];
        }

        Assert.Single(Steps(string.Empty), Grant);
        Assert.Equal(["IgnoreRuleHistory"], Steps("Meresoft.SeoGeoAudit.IgnoreRules"));
        // Every state that a released or preview version could have stored.
        foreach (var state in new[] { "InitialCreate", "ResultScopes", "ScoreMetrics", "AuditLifecycle",
                     "AuditProgressColumns", "SourceRoots", "SiteAuditReports", "ResultProfiles", "ResultTemplates", "IgnoreRules", "IgnoreRuleHistory" })
            Assert.DoesNotContain(Grant, Steps("Meresoft.SeoGeoAudit." + state));
    }
}
