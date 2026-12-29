using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using NSubstitute;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class AuditScoringTests
{
    private static AuditScoring Create() => new(new AuditCheckRegistry(Enum.GetValues<AuditApplicability>().Select(topic =>
    {
        var check = Substitute.For<IAuditCheck>();
        check.Id.Returns(topic.ToString());
        check.AppliesTo.Returns(topic);
        return check;
    })));

    private static AuditRunCheckResult Row(AuditStatus status, AuditSeverity severity = AuditSeverity.Info,
        string topic = "Both", AuditCategory category = AuditCategory.Content) =>
        new() { CheckId = topic, Status = status, Severity = severity, Category = category };

    [Fact]
    public void SeparateBatchesPreserveCoverage()
    {
        var scoring = Create();
        scoring.Add(Enumerable.Repeat(Row(AuditStatus.Passed), 75));
        scoring.Add(Enumerable.Repeat(Row(AuditStatus.Failed), 5));
        scoring.Add(Enumerable.Repeat(Row(AuditStatus.Skipped), 20));
        var m = scoring.Finish();
        Assert.Equal(new Score(93.75m, true, 80, 75, 5, 20, 0), m.Overall);
        Assert.Equal(m.Overall, m.Seo);
        Assert.Equal(m.Overall, m.Geo);
        var snapshot = m.Snapshot(3, DateTime.UnixEpoch);
        Assert.Equal(93.75m, snapshot.HealthScore);
        Assert.Equal(100, snapshot.TotalChecks);
        Assert.Equal(5, snapshot.InfoCount);
        Assert.Contains("Content", snapshot.CategoryScoresJson);
    }

    [Fact]
    public void DistinguishesNoDataFromZero()
    {
        var scoring = Create();
        Assert.Equal(new Score(0, false, 0, 0, 0, 0, 0), scoring.Finish().Overall);
        scoring.Add([Row(AuditStatus.Skipped), Row(AuditStatus.Error)]);
        Assert.Equal(new Score(0, false, 0, 0, 0, 1, 1), scoring.Finish().Overall);
        scoring.Add([Row(AuditStatus.Failed)]);
        Assert.Equal(new Score(0, true, 33.33m, 0, 1, 1, 1), scoring.Finish().Overall);
    }

    [Fact]
    public void WeightsAndTopicsAreIndependent()
    {
        var scoring = Create();
        scoring.Add([Row(AuditStatus.Passed, AuditSeverity.Critical),
            Row(AuditStatus.Failed, AuditSeverity.Warning, "Seo"),
            Row(AuditStatus.Failed, AuditSeverity.Info, "Geo", AuditCategory.Geo),
            Row(AuditStatus.Error, AuditSeverity.Critical)]);
        var m = scoring.Finish();
        Assert.Equal(new Score(71.43m, true, 75, 1, 2, 0, 1), m.Overall);
        Assert.Equal(76.92m, m.Seo!.HealthScore);
        Assert.Equal(90.91m, m.Geo!.HealthScore);
        Assert.Equal(m.Seo, m.Categories["Content"]);
        Assert.True(m.Categories["Geo"].HasScore);
        Assert.False(m.Categories["Technical"].HasScore);
        Assert.Equal(0, m.CriticalCount);
        Assert.Equal(1, m.WarningCount);
    }

    [Fact]
    public void RecommendationsNeverChangeTheScore()
    {
        var scoring = Create();
        scoring.Add([Row(AuditStatus.Passed, AuditSeverity.Critical), Row(AuditStatus.Failed, AuditSeverity.Recommendation)]);
        var m = scoring.Finish();
        Assert.Equal(3, m.Version);
        Assert.Equal(new Score(100, true, 100, 1, 1, 0, 0), m.Overall);
        Assert.Equal(1, m.RecommendationCount);
        Assert.Equal(0, m.InfoCount);
    }

    [Fact]
    public void NotApplicableChecksLeaveCoverageAndTotalsAlone()
    {
        var scoring = Create();
        scoring.Add([Row(AuditStatus.Passed), Row(AuditStatus.NotApplicable), Row(AuditStatus.NotApplicable)]);
        var m = scoring.Finish();
        Assert.Equal(100, m.Overall.Coverage);
        Assert.Equal(2, m.Overall.NotApplicable);
        Assert.Equal(1, m.Snapshot(1, DateTime.UnixEpoch).TotalChecks);
    }

    [Fact]
    public void ClosedSiteCannotExceedTheCap()
    {
        var scoring = Create();
        scoring.Add(Row(AuditStatus.Passed, AuditSeverity.Critical), 1000);
        ScoreBlocker[] blockers = [new(7, BlockerReason.RobotsDisallowAll)];
        scoring.Limit(blockers, false);
        Assert.Equal(100, scoring.Finish().Overall.HealthScore);
        Assert.Equal(blockers, scoring.Finish().Blockers);
        scoring.Limit(blockers, true);
        var m = scoring.Finish();
        Assert.Equal([30m, 30m, 30m], new[] { m.Overall.HealthScore, m.Seo!.HealthScore, m.Geo!.HealthScore });
        Assert.Equal(100, m.Categories["Content"].HealthScore);

        var low = Create();
        low.Add([Row(AuditStatus.Failed)]);
        low.Limit(blockers, true);
        Assert.Equal(0, low.Finish().Overall.HealthScore);
    }

    [Fact]
    public void StoredMetricsKeepTheirVersionAndTopics()
    {
        var scoring = new AuditScoring(new AuditCheckRegistry([]), 2);
        scoring.Add([Row(AuditStatus.Failed, AuditSeverity.Info, "tech.robots.ai-crawlers", AuditCategory.Technical)]);
        var m = scoring.Finish();
        Assert.Equal(2, m.Version);
        Assert.True(m.Geo!.HasScore);
        Assert.False(m.Seo!.HasScore);
        var old = System.Text.Json.JsonSerializer.Deserialize<AuditMetrics>(
            """{"Version":2,"Overall":{"HealthScore":90,"HasScore":true,"Coverage":80,"Passed":9,"Failed":1,"Skipped":0,"Errors":0},"Categories":{},"CriticalCount":0,"WarningCount":1,"InfoCount":0}""")!;
        Assert.Empty(old.Blockers);
        Assert.False(old.Capped);
        Assert.Equal(90, old.Overall.HealthScore);
    }

    [Fact]
    public void RoundsMidpointsToEvenAndRejectsInvalidStatuses()
    {
        Assert.Equal(3.12m, AuditScoring.Percent(1, 32));
        Assert.Equal(9.38m, AuditScoring.Percent(3, 32));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create().Add([Row((AuditStatus)999)]));
    }
}
