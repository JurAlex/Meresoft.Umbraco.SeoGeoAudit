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
    public void RoundsMidpointsToEvenAndRejectsInvalidStatuses()
    {
        Assert.Equal(3.12m, AuditScoring.Percent(1, 32));
        Assert.Equal(9.38m, AuditScoring.Percent(3, 32));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create().Add([Row((AuditStatus)999)]));
    }
}
