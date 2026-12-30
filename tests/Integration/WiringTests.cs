using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.BusinessProfile;
using Microsoft.Extensions.Options;
using NSubstitute;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.GoogleSearchConsole;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.PageSpeedInsights;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Web;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class WiringTests
{
    // Keep method, path, query and headers from the real clients, only replacing the provider origin.
    private sealed class GoogleHandler(Uri origin) : DelegatingHandler(new HttpClientHandler { AllowAutoRedirect = false })
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            Assert.Equal("https", uri.Scheme);
            Assert.Contains(uri.Host, new[] { "example.test", "www.googleapis.com", "oauth2.googleapis.com",
                "searchconsole.googleapis.com", "mybusinessbusinessinformation.googleapis.com" });
            request.RequestUri = new Uri(origin, uri.PathAndQuery);
            return base.SendAsync(request, ct);
        }
    }

    private static ServiceProvider Clients(WireMockServer server, bool timeout = false)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddDbContext<AuditDbContext>(o => o.UseInMemoryDatabase(server.Url!));
        services.Configure<SeoGeoAuditOptions>(o =>
        {
            o.Integrations.PageSpeedInsights.Enabled = true;
            o.Integrations.PageSpeedInsights.ApiKey = "fixture-key";
            o.Integrations.GoogleSearchConsole.Enabled = true;
            o.Integrations.GoogleBusinessProfile.Enabled = true;
            o.Integrations.GoogleBusinessProfile.ClientId = "business-client";
            o.Integrations.GoogleBusinessProfile.ClientSecret = "business-client-secret";
        });
        services.Configure<ExternalServicesOptions>(o =>
        {
            o.Sites[1] = new SiteIntegration { Domain = "example.test", SearchConsoleProperty = "sc-domain:example.test", BusinessLocation = "locations/123" };
            o.Sites[2] = new SiteIntegration { Domain = "other.test", BusinessLocation = "locations/456" };
        });
        services.AddScoped<BusinessProfileClient>();
        services.AddScoped<IGeoBusinessProfile>(sp => sp.GetRequiredService<BusinessProfileClient>());
        services.AddSingleton<IPageSpeedInsightsClient>(sp => sp.GetRequiredService<PageSpeedInsightsClient>());
        if (timeout) services.ConfigureHttpClientDefaults(c => c.ConfigureHttpClient(h => h.Timeout = TimeSpan.FromMilliseconds(100)));
        services.ConfigureHttpClientDefaults(client =>
            client.ConfigurePrimaryHttpMessageHandler(() => new GoogleHandler(new Uri(server.Url!))));
        services.AddSingleton<PageSpeedInsightsClient>();
        services.AddSingleton<GoogleSearchConsoleClient>();
        services.AddSingleton<IGeoSearchReport, GscIntegration>();
        return services.BuildServiceProvider(validateScopes: true);
    }

    [Fact]
    public async Task PageSpeed_ConvertsLighthouseMetricsAndCachesReport()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var server = WireMockServer.Start();
        const string page = "https://example.test/page";
        server.Given(Request.Create().UsingGet().WithPath("/pagespeedonline/v5/runPagespeed")
            .WithParam("url", page).WithParam("strategy", "mobile").WithParam("key", "fixture-key")
            .WithParam("category", "performance"))
            .RespondWith(Response.Create().WithHeader("Content-Type", "application/json").WithBody("""
                {"lighthouseResult":{"audits":{
                  "largest-contentful-paint":{"numericValue":2350},
                  "interaction-to-next-paint":{"numericValue":155},
                  "cumulative-layout-shift":{"numericValue":0.08},
                  "first-contentful-paint":{"numericValue":1250},
                  "server-response-time":{"numericValue":450}
                }}}
                """));
        await using var services = Clients(server);
        var client = services.GetRequiredService<PageSpeedInsightsClient>();
        var report = await client.GetAsync(page, "mobile", timeout.Token);
        Assert.False(report.HasErrors);
        Assert.Equal(2.35m, report.Lcp);
        Assert.Equal(155m, report.Inp);
        Assert.Equal(0.08m, report.Cls);
        Assert.Equal(1.25m, report.Fcp);
        Assert.Equal(0.45m, report.Ttfb);
        Assert.Equal(report, await client.GetAsync(page, "mobile", timeout.Token));
        Assert.Single(server.LogEntries);
    }

    [Fact]
    public async Task SearchConsole_UsesStoredGrantAndFiltersUnverifiedSites()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var server = WireMockServer.Start();
        server.Given(Request.Create().UsingGet().WithPath("/webmasters/v3/sites")
            .WithHeader("Authorization", "Bearer fixture-token"))
            .RespondWith(Response.Create().WithHeader("Content-Type", "application/json").WithBody("""
                {"siteEntry":[
                  {"siteUrl":"sc-domain:example.test","permissionLevel":"siteOwner"},
                  {"siteUrl":"https://other.test/","permissionLevel":"siteUnverifiedUser"}
                ]}
                """));
        await using var services = Clients(server);
        await Grant(services, timeout.Token);
        var sites = await services.GetRequiredService<GoogleSearchConsoleClient>().ListSitesAsync(timeout.Token);
        Assert.Equal("sc-domain:example.test", Assert.Single(sites));
        Assert.Single(server.LogEntries);
    }

    private static async Task Grant(ServiceProvider services, CancellationToken ct, bool expired = false)
    {
        const string key = "GoogleSearchConsole.OAuth.v1";
        var protector = services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("Meresoft.SeoGeoAudit." + key);
        var grant = JsonSerializer.Serialize(new
        {
            AccessToken = "fixture-token", RefreshToken = "fixture-refresh", ExpiresAt = DateTimeOffset.UtcNow.AddHours(expired ? -1 : 1)
        });
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            db.AuditSettings.Add(new AuditSetting
            {
                Id = Guid.NewGuid(), Key = key, ValueJson = JsonSerializer.Serialize(protector.Protect(grant))
            });
            await db.SaveChangesAsync(ct);
        }
    }

    private const string Sites = "/webmasters/v3/sites";
    private const string Psi = "/pagespeedonline/v5/runPagespeed";
    private const string Location = "/v1/locations/123";
    private const string Verified = """{"siteEntry":[{"siteUrl":"sc-domain:example.test","permissionLevel":"siteOwner"}]}""";
    private const string Profile = """
        {"name":"locations/123","title":"Acme","phoneNumbers":{"primaryPhone":"+12025550123"},
         "websiteUri":"https://example.test/","storefrontAddress":{"addressLines":["42 Main St"],"locality":"Boston"}}
        """;

    public static IEnumerable<object[]> Scenarios() =>
        from client in new[] { "gsc", "psi", "gbp" }
        from kind in new[] { "success", "empty", "expired", "429", "timeout", "malformed" }
        select new object[] { client, kind };

    [Theory, MemberData(nameof(Scenarios))]
    public async Task ProviderResponses(string provider, string kind)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        using var server = WireMockServer.Start();
        await using var services = Clients(server, kind == "timeout");
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var path = provider switch
        {
            "gsc" => Sites, "psi" => Psi, _ => Location,
        };
        var body = provider switch
        {
            "gsc" => Verified, "gbp" => Profile,
            _ => """{"lighthouseResult":{"audits":{"largest-contentful-paint":{"numericValue":1500}}}}""",
        };
        var response = Response.Create().WithHeader("Content-Type", "application/json");
        switch (kind)
        {
            case "expired": response.WithStatusCode(401).WithBody("fixture-secret"); break;
            case "429": response.WithStatusCode(429).WithHeader("Retry-After", "90"); break;
            case "timeout": response.WithDelay(TimeSpan.FromMilliseconds(500)).WithBody(body); break;
            case "malformed": response.WithBody("{broken"); break;
            case "empty":
                if (provider == "gbp") response.WithStatusCode(204);
                else response.WithBody(provider == "gsc" ? """{"siteEntry":[]}""" :
                    provider == "psi" ? """{"lighthouseResult":{"audits":{}}}""" : """{"choices":[]}""");
                break;
            default: response.WithBody(body); break;
        }
        var request = Request.Create().WithPath(path);
        request.UsingGet();
        if (provider == "gbp") request.WithHeader("Authorization", "Bearer business-secret");
        server.Given(request).RespondWith(response);
        var ok = kind == "success";
        if (provider == "gsc")
        {
            await Grant(services, ct);
            if (kind == "expired")
                server.Given(Request.Create().UsingPost().WithPath("/token")).RespondWith(Response.Create().WithStatusCode(401));
            var gsc = sp.GetRequiredService<GoogleSearchConsoleClient>();
            if (ok || kind == "empty")
                Assert.Equal(ok ? 1 : 0, (await gsc.ListSitesAsync(ct)).Count);
            else
                await Assert.ThrowsAnyAsync<Exception>(() => gsc.ListSitesAsync(ct));
        }
        else if (provider == "gbp")
        {
            var client = sp.GetRequiredService<BusinessProfileClient>();
            await client.StoreAsync(1, "business-secret", 42, ct);
            var saved = await sp.GetRequiredService<AuditDbContext>().AuditSettings.SingleAsync(ct);
            Assert.Equal(1, saved.SiteId);
            Assert.DoesNotContain("business-secret", saved.ValueJson);
            Assert.Null(await client.GetProfileAsync("https://other.test", ct));
            Assert.Null(await client.GetProfileAsync("https://example.test.invalid", ct));
            if (ok) Assert.Equal(("Acme", "+12025550123", "42 Main St Boston"), await client.GetProfileAsync("https://example.test", ct));
            else if (kind == "empty") Assert.Null(await client.GetProfileAsync("https://example.test", ct));
            else await Assert.ThrowsAsync<HttpRequestException>(() => client.GetProfileAsync("https://example.test", ct));
        }
        else if (provider == "psi")
        {
            var report = await sp.GetRequiredService<PageSpeedInsightsClient>().GetAsync("https://example.test", "desktop", ct);
            Assert.Equal(!ok, report.HasErrors);
            if (ok) Assert.Equal(1.5m, report.Lcp);
        }
        // WireMock writes the entry after the delayed handler returns.
        if (kind == "timeout")
            for (var i = 0; i < 30 && !server.LogEntries.Any(); i++) await Task.Delay(50, ct);
        Assert.NotEmpty(server.LogEntries);
        if (kind == "429") Assert.Single(server.LogEntries);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefreshesExpiredOrRejectedGrantAndChecksSelectedProperty(bool expired)
    {
        using var server = WireMockServer.Start();
        await using var services = Clients(server);
        await Grant(services, default, expired);
        server.Given(Request.Create().UsingGet().WithPath(Sites).WithHeader("Authorization", "Bearer fixture-token"))
            .RespondWith(Response.Create().WithStatusCode(401));
        server.Given(Request.Create().UsingPost().WithPath("/token").WithBody("*refresh_token=fixture-refresh*"))
            .RespondWith(Response.Create().WithBody("""{"access_token":"renewed","expires_in":3600}"""));
        server.Given(Request.Create().UsingGet().WithPath(Sites).WithHeader("Authorization", "Bearer renewed"))
            .RespondWith(Response.Create().WithBody(Verified));
        var client = services.GetRequiredService<GoogleSearchConsoleClient>();
        Assert.Equal("sc-domain:example.test", await client.PropertyAsync("https://example.test/", default));
        Assert.Null(await client.PropertyAsync("sc-domain:other.test", default));
        var selected = services.GetRequiredService<IOptions<ExternalServicesOptions>>().Value.Sites[1];
        selected.SearchConsoleProperty = "https://example.test/";
        Assert.Null(await client.PropertyAsync("https://example.test/", default));
        Assert.Single(server.LogEntries, e => e.RequestMessage?.Path == "/token");
    }

    /// <summary>The first sign-in lasts until the consent is withdrawn: access tokens are renewed on expiry or on a 401.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BusinessProfileRenewsItsGrantOnce(bool expired)
    {
        using var server = WireMockServer.Start();
        await using var services = Clients(server);
        server.Given(Request.Create().UsingPost().WithPath("/token").WithBody("*code=fixture-code*"))
            .RespondWith(Response.Create().WithBody($$"""{"access_token":"first","refresh_token":"business-refresh","expires_in":{{(expired ? 1 : 3600)}}}"""));
        server.Given(Request.Create().UsingPost().WithPath("/token")
            .WithBody(new WireMock.Matchers.WildcardMatcher("*refresh_token=business-refresh*client_id=business-client&client_secret=business-client-secret*")))
            .RespondWith(Response.Create().WithBody("""{"access_token":"renewed","expires_in":3600}"""));
        server.Given(Request.Create().UsingGet().WithPath(Location).WithHeader("Authorization", "Bearer first"))
            .RespondWith(Response.Create().WithStatusCode(401));
        server.Given(Request.Create().UsingGet().WithPath(Location).WithHeader("Authorization", "Bearer renewed"))
            .RespondWith(Response.Create().WithBody(Profile));

        await InScope(services, c => c.StoreAsync(1, "manual-token", 7, default));
        await InScope(services, c => c.ExchangeAsync(1, "fixture-code", "verifier", "https://example.test/callback", 42, default));
        // Pages of one audit ask at the same time.
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => InScope(services, async c =>
            Assert.Equal("Acme", (await c.GetProfileAsync("https://example.test", default))!.Value.Name))));

        // One request for the code and one renewal.
        Assert.Equal(2, server.LogEntries.Count(e => e.RequestMessage?.Path == "/token"));
        // An expired token is not even tried.
        Assert.Equal(!expired, server.LogEntries.Any(e => e.RequestMessage?.Path == Location && e.RequestMessage.Headers!["Authorization"].Contains("Bearer first")));
        await using var scope = services.CreateAsyncScope();
        // The sign-in replaced the token supplied before.
        var saved = await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditSettings.SingleAsync();
        Assert.Equal(("BusinessProfile.OAuth.v1", 1, 42), (saved.Key, saved.SiteId, saved.UpdatedByUserId));
        Assert.DoesNotContain("business-refresh", saved.ValueJson);
        // Another site or a changed location cannot use the grant.
        Assert.Null(await scope.ServiceProvider.GetRequiredService<BusinessProfileClient>().GetProfileAsync("https://other.test", default));
        services.GetRequiredService<IOptions<ExternalServicesOptions>>().Value.Sites[1].BusinessLocation = "locations/999";
        await Assert.ThrowsAsync<HttpRequestException>(() => scope.ServiceProvider.GetRequiredService<BusinessProfileClient>()
            .GetProfileAsync("https://example.test", default));
    }

    [Theory]
    [InlineData(400, System.Net.HttpStatusCode.Unauthorized)]
    [InlineData(200, null)]
    public async Task BusinessProfileReportsAWithdrawnConsent(int status, System.Net.HttpStatusCode? expected)
    {
        using var server = WireMockServer.Start();
        await using var services = Clients(server);
        server.Given(Request.Create().UsingPost().WithPath("/token").WithBody("*code=fixture-code*"))
            .RespondWith(Response.Create().WithBody("""{"access_token":"first","refresh_token":"business-refresh","expires_in":1}"""));
        server.Given(Request.Create().UsingPost().WithPath("/token").WithBody("*refresh_token=business-refresh*"))
            .RespondWith(Response.Create().WithStatusCode(status).WithBody("""{"error":"invalid_grant"}"""));
        await InScope(services, c => c.ExchangeAsync(1, "fixture-code", "verifier", "https://example.test/callback", 42, default));
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => InScope(services, c => c.GetProfileAsync("https://example.test", default)));
        Assert.Equal(expected, error.StatusCode);
        // A supplied token replaces the broken grant.
        server.Given(Request.Create().UsingGet().WithPath(Location).WithHeader("Authorization", "Bearer manual-token"))
            .RespondWith(Response.Create().WithBody(Profile));
        await InScope(services, c => c.StoreAsync(1, "manual-token", 7, default));
        await InScope(services, async c => Assert.NotNull(await c.GetProfileAsync("https://example.test", default)));
    }

    private static async Task InScope(ServiceProvider services, Func<BusinessProfileClient, Task> action)
    {
        await using var scope = services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<BusinessProfileClient>());
    }

    [Theory]
    [InlineData("""{"rows":[]}""", AuditStatus.Skipped)]
    [InlineData("""{"rows":[{"impressions":0}]}""", AuditStatus.Failed)]
    [InlineData("""{"rows":[{"impressions":3}]}""", AuditStatus.Passed)]
    [InlineData("{", AuditStatus.Error)]
    public async Task GenerativeReportDistinguishesAbsenceZeroAndFailure(string report, AuditStatus expected)
    {
        using var server = WireMockServer.Start();
        await using var services = Clients(server);
        await Grant(services, default);
        server.Given(Request.Create().WithPath(Sites)).RespondWith(Response.Create().WithBody(Verified));
        server.Given(Request.Create().WithPath("/*/rest")).RespondWith(Response.Create().WithBody("""
            {"schemas":{"SearchAnalyticsQueryRequest":{"properties":{"scope":{"enum":["generative"]}}}}}
            """));
        server.Given(Request.Create().UsingPost().WithPath("/*/searchAnalytics/query")).RespondWith(Response.Create().WithBody(report));
        using var http = new HttpClient();
        var result = await new AiVisibilityGscCheck().ExecuteAsync(Context(services, http), default);
        Assert.Equal(expected, result.Status);
    }

    private static AuditContext Context(IServiceProvider services, HttpClient http) => new()
    {
        Url = "https://example.test/page", SiteDomain = "https://example.test", Culture = "en-US",
        Http = http, Services = services, Thresholds = new Dictionary<string,string>()
    };
    [Fact]
    public async Task PersistsBothDeviceMeasurementsAndHonorsRetryAfter()
    {
        using var server = WireMockServer.Start();
        await using var services = Clients(server);
        foreach (var strategy in new[] { "desktop", "mobile" })
        {
            var value = strategy == "desktop" ? 1200 : 3500;
            server.Given(Request.Create().WithPath(Psi).WithParam("strategy", strategy))
                .RespondWith(Response.Create().WithBody(JsonSerializer.Serialize(new
                {
                    lighthouseResult = new { audits = new Dictionary<string,object>
                        { ["largest-contentful-paint"] = new { numericValue = value } } }
                })));
        }
        using var http = new HttpClient();
        var context = Context(services, http);
        var check = new LcpCheck();
        var result = await check.ExecuteAsync(context, default);
        Assert.Equal(AuditStatus.Passed, result.Status);
        using var details = JsonDocument.Parse(result.DetailsJson!);
        Assert.Equal(1.2m, details.RootElement.GetProperty("desktop").GetProperty("Lcp").GetDecimal());
        Assert.Equal(3.5m, details.RootElement.GetProperty("mobile").GetProperty("Lcp").GetDecimal());
        Assert.Equal(result.DetailsJson, (await check.ExecuteAsync(context, default)).DetailsJson);
        Assert.Equal(2, server.LogEntries.Count());
        server.Reset();
        server.Given(Request.Create().WithPath(Psi)).InScenario("retry").WillSetStateTo("ready")
            .RespondWith(Response.Create().WithStatusCode(429).WithHeader("Retry-After", "2"));
        server.Given(Request.Create().WithPath(Psi)).InScenario("retry").WhenStateIs("ready")
            .RespondWith(Response.Create().WithBody("""{"lighthouseResult":{"audits":{"largest-contentful-paint":{"numericValue":1000}}}}"""));
        var start = System.Diagnostics.Stopwatch.StartNew();
        var retry = await services.GetRequiredService<PageSpeedInsightsClient>().GetAsync("https://example.test/other", "desktop", default);
        Assert.Equal(1m, retry.Lcp);
        Assert.True(start.Elapsed >= TimeSpan.FromSeconds(2));
        Assert.Equal(2, server.LogEntries.Count());
    }

    [Theory]
    [InlineData("Acme", "+1 (202) 555-0123", "42 Main St, Boston", null)]
    [InlineData("Other", "+12025550123", "42 Main St Boston", "name")]
    [InlineData("Acme", "100", "42 Main St Boston", "phone")]
    [InlineData("Acme", "+12025550123", "43 Main St Boston", "address")]
    public async Task ComparesSelectedLocation(string name, string phone, string address, string? mismatch)
    {
        using var server = WireMockServer.Start();
        await using var services = Clients(server);
        await using var scope = services.CreateAsyncScope();
        var client = scope.ServiceProvider.GetRequiredService<BusinessProfileClient>();
        await client.StoreAsync(1, "token", 1, default);
        server.Given(Request.Create().WithPath(Location)).RespondWith(Response.Create().WithBody(Profile));
        server.Given(Request.Create().WithPath("/page")).RespondWith(Response.Create().WithBody($$"""
            <script type="application/ld+json">
            {"@type":"LocalBusiness","name":"{{name}}","telephone":"{{phone}}","address":"{{address}}"}
            </script>
            """));
        using var http = new HttpClient(new GoogleHandler(new Uri(server.Url!)));
        var result = await new NapGbpCheck().ExecuteAsync(Context(scope.ServiceProvider, http), default);
        Assert.Equal(mismatch == null ? AuditStatus.Passed : AuditStatus.Failed, result.Status);
        if (mismatch != null) Assert.EndsWith(mismatch, result.Message);
        var data = IntegrationEvidence.Read(services.GetRequiredService<IDataProtectionProvider>(),
            "geo.nap.gbp", "https://example.test/page", result.DetailsJson);
        Assert.Equal(name, data!.Value.GetProperty("site").GetProperty("name").GetString());
    }

    [Fact]
    public async Task AnalyticsReadsProtectedEvidenceOnlyForGrantedSitesWithoutNewProviderCalls()
    {
        using var server = WireMockServer.Start();
        await using var services = Clients(server);
        await Grant(services, default);
        server.Given(Request.Create().WithPath(Sites)).RespondWith(Response.Create().WithBody(Verified));
        server.Given(Request.Create().UsingPost().WithPath("/*/searchAnalytics/query")).RespondWith(Response.Create().WithBody("""
            {"rows":[{"keys":["2026-01-02"],"clicks":2,"impressions":10,"position":1,"ctr":0.2},
                     {"keys":["2026-01-01"],"clicks":2,"impressions":30,"position":5,"ctr":0.0667}]}
            """));
        using var http = new HttpClient();
        var context = Context(services, http);
        var search = await new AiVisibilityGscCheck().ExecuteAsync(context, default);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var run = new AuditRun { Id = Guid.NewGuid(), SiteId = 1, Status = AuditRunStatus.Completed };
        db.Add(run);
        void Add(string id, string? details)
        {
            var row = new AuditRunCheckResult { Id = Guid.NewGuid(), AuditRunId = run.Id,
                CheckId = id, PageUrl = context.Url, DetailsJson = details };
            db.Add(row);
            db.Add(new ResultScope(row.Id,run.Id,1,"en-US"));
        }
        Add("geo.ai-visibility.chatgpt", "private-answer");
        Add("geo.ai-visibility.gsc", search.DetailsJson);
        Add("geo.ai-visibility.perplexity", "broken");
        Add("perf.lcp", """{"mobile":{"Lcp":1.5},"desktop":{"Lcp":1.2}}""");
        Add("perf.inp", null);
        await db.SaveChangesAsync();
        var calls = server.LogEntries.Count();
        var controller = new Backoffice.Controllers.AnalyticsController(db,
            services.GetRequiredService<IDataProtectionProvider>());
        var content = Substitute.For<IUmbracoContextFactory>();
        var umbraco = Substitute.For<IUmbracoContext>();
        umbraco.Content.Returns((global::Umbraco.Cms.Core.PublishedCache.IPublishedContentCache?)null);
        content.EnsureUmbracoContext().Returns(_ => new UmbracoContextReference(umbraco, false, Substitute.For<IUmbracoContextAccessor>()));
        await using var site = new ServiceCollection().AddSingleton(content)
            .AddSingleton(Substitute.For<global::Umbraco.Cms.Core.Services.Navigation.IDocumentNavigationQueryService>()).BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = site };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        var identity = new ClaimsIdentity([new Claim("SeoGeoAudit.Site","1")],"tests");
        httpContext.User = new ClaimsPrincipal(identity);
        Assert.IsType<ForbidResult>(await controller.Get(2,default));
        async Task<JsonElement> Get(int id) => JsonSerializer.SerializeToElement(
            Assert.IsType<OkObjectResult>(await controller.Get(id,default)).Value, JsonSerializerOptions.Web);
        var report = await Get(1);
        Assert.False(report.TryGetProperty("budget", out _));
        Assert.DoesNotContain("private-answer", report.ToString());
        Assert.DoesNotContain("fixture-secret", report.ToString());
        Assert.Equal(1, report.GetProperty("performance").GetProperty("total").GetInt32());
        var data = report.GetProperty("search").GetProperty("data");
        Assert.Equal(4m, data.GetProperty("position").GetDecimal());
        Assert.Equal(.1m, data.GetProperty("ctr").GetDecimal());
        identity.AddClaim(new Claim(ClaimTypes.Role,"admin"));
        var other = await Get(2);
        Assert.DoesNotContain("private-answer",other.ToString());
        Assert.False(other.TryGetProperty("budget", out _));
        Assert.Equal(calls,server.LogEntries.Count());
    }

    [Fact]
    public async Task ConnectionTestRequiresIntegrationPermissionAndRejectsLegacyProviders()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        var sites = host.Services.GetRequiredService<IOptions<ExternalServicesOptions>>().Value.Sites;
        sites[1] = new SiteIntegration { Domain = "example.test", BusinessLocation = "locations/123" };
        const string api = TestHost.Api + "/integrations";
        Assert.Equal("disabled", (await (await client.PostAsync(api + "/1/test/googleSearchConsole", null))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await client.PostAsync(api + "/1/test/OpenAI", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await client.GetAsync(api + "/sites")).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await client.PostAsync(api + "/1/test/OpenAI?confirmPaid=true", null)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(api + "/1/business-profile", "fake")).StatusCode);
    }
}
