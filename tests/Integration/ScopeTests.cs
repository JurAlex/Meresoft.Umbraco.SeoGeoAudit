using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class ScopeTests
{
    private static async Task<(AuditRun Run, IReadOnlyList<RunResultDto> Rows)> Execute(TestHost host, AuditOptions options)
    {
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().RunAsync(options);
        var page = await client.GetFromJsonAsync<PageResponse<RunResultDto>>($"{TestHost.Api}/runs/{run.Id}/results?pageSize=200");
        return (run, page!.Items);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task FlagsRestrictExplicitSelection(bool performance, bool geo)
    {
        await using var host = new TestHost();
        var (_, rows) = await Execute(host, new AuditOptions
        {
            Full = true, IncludePerformance = performance, IncludeGeo = geo,
            OnlyChecks = ["perf.lcp", "geo.llms-txt.exists", "onpage.title.exists"]
        });
        Assert.Equal(3 + (performance ? 3 : 0) + (geo ? 1 : 0), rows.Count);
        Assert.Empty(host.PsiCalls);
        Assert.All(rows.Where(r => r.CheckId == "perf.lcp"), r => Assert.Equal("Skipped", r.Status));
        var empty = await Execute(host, new AuditOptions { Full = true, OnlyChecks = [] });
        Assert.Empty(empty.Rows);
    }

    [Fact]
    public async Task UnknownChecksAreRejected()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync(TestHost.Api + "/runs", new { onlyChecks = new[] { "bad.id" } });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("bad.id", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(2, 2, false)]
    [InlineData(3, 2, true)]
    [InlineData(3, 3, false)]
    public async Task PageAndPsiLimitsAreSeparate(int pages, int limit, bool truncated)
    {
        await using var host = new TestHost { PageCount = pages, OptionsSetup = o =>
        {
            o.Engine.MaxPagesPerRun = limit;
            o.Integrations.PageSpeedInsights.Enabled = true;
            o.Integrations.PageSpeedInsights.MaxPagesPerRun = 2;
        }};
        var (run, rows) = await Execute(host, new AuditOptions
        {
            Full = true, IncludePerformance = true, OnlyChecks = ["perf.lcp", "perf.inp"]
        });
        Assert.Equal(truncated, run.ErrorMessage?.StartsWith("Truncated:") == true);
        Assert.Equal(limit * 2, rows.Count);
        Assert.Equal(2, host.PsiCalls.Count(c => c == "desktop"));
        Assert.Equal(2, host.PsiCalls.Count(c => c == "mobile"));
        Assert.Equal((limit - 2) * 2, rows.Count(r => r.Status == "Skipped" && r.Message!.Contains("limit")));
    }

    [Fact]
    public async Task SamePathAndLanguageVariantsRetainTheirOwnContext()
    {
        await using var host = new TestHost { MultiSite = true };
        var (_, rows) = await Execute(host, new AuditOptions { Full = true, OnlyChecks = ["perf.lcp"], IncludePerformance = true });
        Assert.Equal(5, rows.Count);
        Assert.Equal(5, rows.Select(r => (r.SiteId, r.DocumentId, r.Culture, r.PageUrl)).Distinct().Count());
        Assert.DoesNotContain(rows, r => r.DocumentId == 2 && r.Culture == "fr-FR");
        Assert.All(rows.Where(r => r.SiteId == 3), r => Assert.Equal("https://second.test/1", r.PageUrl));
        var selected = await Execute(host, new AuditOptions
            { Full = true, SiteId = 1, Culture = "fr-FR", OnlyChecks = ["onpage.title.exists"] });
        Assert.Equal("fr-FR", Assert.Single(selected.Rows).Culture);
    }

    [Fact]
    public async Task ExcludedTypeAndCustomThresholds()
    {
        await using var host = new TestHost { MultiSite = true, HasTitle = true, OptionsSetup = o =>
        {
            o.Scope.ExcludeDocumentTypes = ["hidden"];
            o.Thresholds.TitleLengthMin = 5;
            o.Thresholds.TitleLengthMax = 8;
            o.Thresholds.MinInternalLinks = 0;
        }};
        var (before, rows) = await Execute(host, new AuditOptions
            { Full = true, SiteId = 1, OnlyChecks = ["onpage.title.length", "onpage.links.internal-count"] });
        Assert.Equal(4, rows.Count);
        Assert.All(rows, r => Assert.Equal("Passed", r.Status));
        host.HasTitle = false;
        var (after, _) = await Execute(host, new AuditOptions
            { Full = true, SiteId = 1, OnlyChecks = ["onpage.title.length", "onpage.title.exists"] });
        using var client = host.CreateClient();
        var diff = await client.GetFromJsonAsync<AuditDiffDto>($"{TestHost.Api}/runs/{after.Id}/diff/{before.Id}");
        Assert.Equal(0, diff!.NewIssues);
        Assert.Equal(2, diff.WithoutBaseline);
        Assert.Equal(2, diff.Entries.Select(e => e.PageUrl).Distinct().Count());
    }
}
