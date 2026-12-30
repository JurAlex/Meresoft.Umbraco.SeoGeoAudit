using System.Net.Http.Json;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Xunit;
using static System.Net.HttpStatusCode;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Access that follows from the section and the start nodes of an Umbraco user without any extra claims.</summary>
public sealed class UmbracoAccessTests
{
    private const string Runs = TestHost.Api + "/runs";

    private static HttpClient Member(TestHost host, bool section, params int[] startNodes)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "member");
        host.SignIn(section, startNodes);
        return client;
    }

    private static async Task<Guid> RunAsync(TestHost host, int? site)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>()
            .RunAsync(new AuditOptions { Full = true, SiteId = site, OnlyChecks = ["onpage.title.exists"] })).Id;
    }

    [Fact]
    public async Task TheSectionIsRequired()
    {
        await using var host = new TestHost();
        using var client = Member(host, false, -1);
        Assert.Equal(Forbidden, (await client.GetAsync(Runs)).StatusCode);
        Assert.Equal(Forbidden, (await client.PostAsync(TestHost.Api + "/page/1", null)).StatusCode);
    }

    [Fact]
    public async Task RootAccessCoversEverySiteAndTheScheduledAudit()
    {
        await using var host = new TestHost { MultiSite = true };
        using var client = Member(host, true, -1);
        var all = await RunAsync(host, null);
        Assert.Contains(all.ToString(), await client.GetStringAsync(Runs));
        Assert.Equal(OK, (await client.GetAsync($"{Runs}/{all}/export")).StatusCode);
        Assert.Equal(OK, (await client.GetAsync(TestHost.Api + "/dashboard?categories=OnPage")).StatusCode);
        var scope = await client.GetFromJsonAsync<JsonElement>(Runs + "/scope");
        Assert.True(scope.GetProperty("all").GetBoolean());
        Assert.Equal(2, scope.GetProperty("sites").GetArrayLength());
        // Settings and provider credentials stay with administrators.
        Assert.Equal(Forbidden, (await client.GetAsync(TestHost.Api + "/settings")).StatusCode);
        Assert.Equal(Forbidden, (await client.GetAsync(TestHost.Api + "/integrations/sites")).StatusCode);
    }

    [Fact]
    public async Task ASiteRootLimitsReportsToThatSite()
    {
        await using var host = new TestHost { MultiSite = true };
        using var client = Member(host, true, 1);
        var (own, other, all) = (await RunAsync(host, 1), await RunAsync(host, 3), await RunAsync(host, null));
        var history = await client.GetStringAsync(Runs);
        Assert.Contains(own.ToString(), history);
        Assert.DoesNotContain(other.ToString(), history);
        Assert.DoesNotContain(all.ToString(), history);
        Assert.Equal(NotFound, (await client.GetAsync($"{Runs}/{other}/results")).StatusCode);
        Assert.Equal(Forbidden, (await client.PostAsJsonAsync(Runs, new { full = true, siteId = 3 })).StatusCode);
        Assert.Equal(Forbidden, (await client.PostAsJsonAsync(Runs, new { full = true })).StatusCode);
        Assert.Equal(Accepted, (await client.PostAsJsonAsync(Runs, new { full = true, siteId = 1, onlyChecks = new[] { "onpage.title.exists" } })).StatusCode);
    }

    [Fact]
    public async Task AStartNodeInsideASiteAllowsItsPagesOnly()
    {
        await using var host = new TestHost();
        using var client = Member(host, true, 2);
        var site = await RunAsync(host, 1);
        Assert.DoesNotContain(site.ToString(), await client.GetStringAsync(Runs));
        Assert.Equal(Forbidden, (await client.GetAsync(TestHost.Api + "/page/1?culture=en-US")).StatusCode);
        Assert.Equal(Forbidden, (await client.PostAsync(TestHost.Api + "/page/3?culture=en-US", null)).StatusCode);
        Assert.Equal(OK, (await client.PostAsync(TestHost.Api + "/page/2?culture=en-US", null)).StatusCode);
        var page = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/page/2?culture=en-US");
        // The page's rows from the site audit and from its own audit.
        Assert.Equal(2, page.GetProperty("history").GetArrayLength());

        var started = await client.PostAsync(TestHost.Api + "/page/2?culture=en-US&background=true", null);
        var run = (await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("runId").GetGuid();
        Assert.Equal(OK, (await client.GetAsync($"{Runs}/{run}/progress")).StatusCode);
        Assert.Equal(NotFound, (await client.GetAsync($"{Runs}/{run}")).StatusCode);
    }

    /// <summary>The host grants integrations per site. The section and its start nodes must not extend that grant.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public async Task TheSectionDoesNotWidenAnIntegrationsGrant(int startNode)
    {
        await using var host = new TestHost { MultiSite = true };
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "connector");
        host.SignIn(true, startNode);
        Assert.Equal(Forbidden, (await client.PutAsJsonAsync(TestHost.Api + "/integrations/3/business-profile", "token")).StatusCode);
        Assert.Equal(Forbidden, (await client.PostAsync(TestHost.Api + "/integrations/3/test/pageSpeedInsights", null)).StatusCode);
        Assert.Equal(Forbidden, (await client.GetAsync(TestHost.Api + "/analytics/3")).StatusCode);
        // The granted site still works.
        Assert.Equal(OK, (await client.GetAsync(TestHost.Api + "/analytics/1")).StatusCode);
    }

    /// <summary>Two roots on one host share a report. Its measurements need a grant for both of them.</summary>
    [Fact]
    public async Task AnalyticsOfASharedReportNeedAGrantForEveryRoot()
    {
        await using var host = new TestHost { MultiSite = true, SharedHost = true, OptionsSetup = o => o.Integrations.PageSpeedInsights.Enabled = true };
        await using (var scope = host.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>()
                .RunAsync(new AuditOptions { Full = true, SiteId = 1, IncludePerformance = true, OnlyChecks = ["perf.lcp"] });
        using var admin = host.CreateClient();
        var url = TestHost.Api + "/analytics/1";
        Assert.NotEqual(JsonValueKind.Null, (await admin.GetFromJsonAsync<JsonElement>(url)).GetProperty("performance").ValueKind);
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "connector");
        host.SignIn(true, -1);
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>(url)).GetProperty("performance").ValueKind);
    }
}
