using System.Net;
using System.Security.Claims;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using Umbraco.Cms.Core.Web;
using Xunit;
using static System.Net.HttpStatusCode;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class SecurityTests
{
    private const string Runs = TestHost.Api + "/runs";
    private const string OAuth = "/umbraco/backoffice/seogeoaudit/gsc/";

    [Theory]
    [InlineData(null, Unauthorized)]
    [InlineData("editor", Forbidden)]
    [InlineData("analyst", Forbidden)]
    [InlineData("integration", BadRequest)]
    public async Task SharedOAuthRequiresAdministrator(string? token, HttpStatusCode expected)
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = token == null ? null : new("Bearer", token);
        foreach (var endpoint in new[] { "authorize", "callback?code=private-value&state=test" })
        {
            using var response = await client.GetAsync(OAuth + endpoint);
            Assert.Equal(expected, response.StatusCode);
            Assert.DoesNotContain("private-value", await response.Content.ReadAsStringAsync());
        }
        if (token == "analyst")
        {
            Assert.Equal(OK, (await client.GetAsync(TestHost.Api + "/integrations/sites")).StatusCode);
            Assert.Equal(Forbidden, (await client.GetAsync(TestHost.Api + "/analytics/3")).StatusCode);
            var input = new SeoGeoAuditOptions();
            input.Integrations.GoogleSearchConsole.ClientId = "changed";
            Assert.Equal(Forbidden, (await client.PutAsJsonAsync(TestHost.Api + "/settings", input)).StatusCode);
        }
    }

    [Fact]
    public async Task BothSidesOfDiffAndExportsRequireSiteAccess()
    {
        await using var host = new TestHost { MultiSite = true };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var first = await service.RunAsync(new AuditOptions { Full = true, SiteId = 1, OnlyChecks = ["onpage.title.exists"] });
        var other = await service.RunAsync(new AuditOptions { Full = true, SiteId = 3, OnlyChecks = ["perf.lcp"], IncludePerformance = true });
        Assert.Contains(other.Id.ToString(), await client.GetStringAsync(Runs));
        client.DefaultRequestHeaders.Authorization = new("Bearer", "outside");
        Assert.Equal(Forbidden, (await client.GetAsync(Runs)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "reader");
        var history = await client.GetStringAsync(Runs);
        Assert.Contains(first.Id.ToString(), history);
        Assert.DoesNotContain(other.Id.ToString(), history);
        Assert.Equal(OK, (await client.GetAsync($"{Runs}/{first.Id}/results")).StatusCode);
        Assert.Equal(Forbidden, (await client.GetAsync($"{Runs}/{first.Id}/export")).StatusCode);
        Assert.Equal(Forbidden, (await client.PostAsJsonAsync(Runs, new { siteId = 1 })).StatusCode);
        Assert.Equal(Forbidden, (await client.GetAsync(OAuth + "authorize")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        Assert.Equal(OK, (await client.GetAsync($"{Runs}/{first.Id}/export")).StatusCode);
        foreach (var path in new[] { $"{other.Id}", $"{other.Id}/results", $"{other.Id}/problems", $"{other.Id}/progress", $"{other.Id}/export",
            $"{first.Id}/diff/{other.Id}", $"{other.Id}/diff/{first.Id}" })
            Assert.Equal(NotFound, (await client.GetAsync($"{Runs}/{path}")).StatusCode);
        Assert.Equal(NotFound, (await client.PostAsync($"{Runs}/{other.Id}/cancel", null)).StatusCode);
        Assert.Equal(Forbidden, (await client.PostAsync(TestHost.Api + "/page/2", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "other");
        Assert.Equal(Forbidden, (await client.PostAsync(TestHost.Api + "/page/1", null)).StatusCode);
        Assert.Equal(Forbidden, (await client.PostAsJsonAsync(Runs, new { siteId = 1 })).StatusCode);
        Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditRuns.CountAsync());
        Assert.Empty(host.PsiCalls);
    }

    [Fact]
    public async Task GateCoversGlobalRunsAndReleasesOnExit()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        var gate = host.Services.GetRequiredService<SiteRunGate>();
        var request = new { siteId = 1, onlyChecks = Array.Empty<string>() };
        using (gate.Enter(1))
        {
            using var second = gate.Enter(3);
            Assert.Throws<SiteBusyException>(() => gate.Enter(null));
            Assert.Equal(Conflict, (await client.PostAsJsonAsync(Runs, request)).StatusCode);
            Assert.Equal(Conflict, (await client.PostAsync(TestHost.Api + "/page/1?culture=en-US", null)).StatusCode);
        }
        using (gate.Enter(null)) Assert.Throws<SiteBusyException>(() => gate.Enter(1));
        Assert.Equal(Accepted, (await client.PostAsJsonAsync(Runs, request)).StatusCode);
    }

    [Fact]
    public async Task LegacyLogsCannotBeChangedByEditors()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AuditDbContext>();
        var run = await sp.GetRequiredService<ISeoGeoAuditService>().RunAsync(new AuditOptions
            { Full = true, SiteId = 1, OnlyChecks = ["onpage.title.exists"] });
        var row = await db.AuditRunCheckResults.SingleAsync(r => r.AuditRunId == run.Id && r.DocumentId == 1);
        var log = new AuditFixLog { Id = Guid.NewGuid(), CheckResultId = row.Id, CheckId = row.CheckId,
            DocumentId = 1, Culture = "en-US", BeforeJson = "{}", AfterJson = "{}" };
        db.Add(log);
        await db.SaveChangesAsync();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        Assert.Equal(NotFound, (await client.PostAsync($"{TestHost.Api}/fix/{row.Id}", null)).StatusCode);
        Assert.Equal(NotFound, (await client.PostAsync($"{TestHost.Api}/fix/{log.Id}/rollback", null)).StatusCode);
        Assert.False((await db.AuditFixLogs.AsNoTracking().SingleAsync()).IsRolledBack);
        Assert.False(File.Exists(host.Robots));
    }

    [Fact]
    public async Task SettingsAndInvalidOAuthStateDoNotExposeSecrets()
    {
        const string secret = "fixture-secret-value";
        await using var host = new TestHost { OptionsSetup = o =>
        {
            o.Integrations.GoogleSearchConsole.Enabled = true;
            o.Integrations.GoogleSearchConsole.ClientSecret = secret;
            o.Integrations.PageSpeedInsights.ApiKey = secret;
        }};
        using var client = host.CreateClient();
        var url = TestHost.Api + "/settings";
        var settings = await client.GetStringAsync(url);
        Assert.DoesNotContain(secret, settings);
        Assert.DoesNotContain("fixRollbackDays", settings, StringComparison.OrdinalIgnoreCase);
        var input = new SeoGeoAuditOptions();
        input.Integrations.PageSpeedInsights.ApiKey = secret;
        Assert.Equal(NoContent, (await client.PutAsJsonAsync(url, input)).StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        Assert.DoesNotContain(secret, (await db.AuditSettings.SingleAsync()).ValueJson);
        var protector = host.Services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("Meresoft.SeoGeoAudit.Gsc.State.v1").ToTimeLimitedDataProtector();
        foreach (var (owner, state) in new[] { (42, "wrong"), (43, "expected") })
        {
            var data = System.Text.Json.JsonSerializer.Serialize(new { UserId = owner, State = state, Verifier = secret, RedirectUri = "https://example.test/" });
            using var request = new HttpRequestMessage(HttpMethod.Get, OAuth + "callback?state=expected&code=" + secret);
            request.Headers.Add("Cookie", "__Host-SeoGeoGsc=" + protector.Protect(data, TimeSpan.FromMinutes(1)));
            using var response = await client.SendAsync(request);
            Assert.Equal(BadRequest, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("Invalid authorization state", body);
            Assert.DoesNotContain(secret, body);
        }
        client.DefaultRequestHeaders.Authorization = new("Bearer", "reader");
        Assert.Equal(Forbidden, (await client.GetAsync(url)).StatusCode);
        Assert.Contains(host.Messages, entry => entry.Contains("settings updated"));
        Assert.DoesNotContain(host.Messages, entry => entry.Contains(secret));
    }

    [Fact]
    public async Task CsvRoundTripsQuotedCellsAndNeutralizesFormulas()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var id = Guid.NewGuid();
        db.Add(new AuditRun { Id = id, SiteId = 1 });
        const string message = "  =1,\"quoted\"\r\nnext";
        db.Add(new AuditRunCheckResult { Id = Guid.NewGuid(), AuditRunId = id, CheckId = "+formula", Message = message, PageUrl = "\tvalue" });
        await db.SaveChangesAsync();
        using var parser = new TextFieldParser(new StringReader(await client.GetStringAsync($"{Runs}/{id}/export"))) { TrimWhiteSpace = false };
        parser.SetDelimiters(",");
        var header = parser.ReadFields()!;
        Assert.Equal(17, header.Length);
        Assert.Equal("priority", header[10]);
        var row = parser.ReadFields()!;
        Assert.Equal(17, row.Length);
        Assert.Empty(row[10]);
        Assert.Equal("ConfigurationFingerprint", header[12]);
        Assert.Empty(row[12]);
        Assert.Equal("ConfigurationNote", header[13]);
        Assert.Contains("Unknown audit configuration", row[13]);
        Assert.Equal("Profile", header[14]);
        Assert.Equal("resolutionTarget", header[11]);
        Assert.Empty(row[11]);
        Assert.Equal("'+formula", row[0]);
        Assert.Equal("'" + message, row[4]);
        Assert.Equal("'\tvalue", row[5]);
        Assert.True(parser.EndOfData);
    }
}
