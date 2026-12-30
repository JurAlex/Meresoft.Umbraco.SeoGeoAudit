using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Score limits, document profiles and older reports through the public API.</summary>
public sealed class ScoringV3Tests
{
    private const string Runs = TestHost.Api + "/runs";
    private const string Profiles = TestHost.Api + "/settings/profiles";

    private static async Task<AuditRun> RunAsync(TestHost host, params string[] checks)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().RunAsync(new AuditOptions
            { Full = true, IncludeGeo = true, OnlyChecks = checks.Length == 0 ? null : checks });
    }

    private static async Task<IReadOnlyList<RunResultDto>> RowsAsync(HttpClient client, Guid run, string filter = "") =>
        (await client.GetFromJsonAsync<PageResponse<RunResultDto>>($"{Runs}/{run}/results?pageSize=200{filter}"))!.Items;

    [Fact]
    public async Task TruncatedNoindexIsOnlyPossible()
    {
        await using var host = new TestHost
        {
            HasTitle = true,
            OptionsSetup = o => o.Engine.MaxPagesPerRun = 1,
            ObserveRequest = (http, next) =>
            {
                http.Response.Headers["X-Robots-Tag"] = "noindex";
                return next(http);
            }
        };
        using var client = host.CreateClient();
        var run = await RunAsync(host, "onpage.title.exists");
        Assert.Contains("Truncated", run.ErrorMessage);
        Assert.Equal(100, run.HealthScore);
        var detail = await client.GetFromJsonAsync<JsonElement>($"{Runs}/{run.Id}");
        var metrics = detail.GetProperty("metrics");
        Assert.False(metrics.GetProperty("capped").GetBoolean());
        Assert.True(metrics.GetProperty("blockers")[0].GetProperty("possible").GetBoolean());
        Assert.Contains("Possible blocker", await client.GetStringAsync($"{Runs}/{run.Id}/export?format=md"));
        Assert.Contains("Possible", await client.GetStringAsync($"{Runs}/{run.Id}/export"));
        var dashboard = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/dashboard?categories=OnPage&siteId=1");
        Assert.Equal(100, dashboard.GetProperty("items")[0].GetProperty("healthScore").GetDecimal());
    }

    [Fact]
    public async Task ClosedSiteIsLimitedInEveryReport()
    {
        await using var host = new TestHost { HasTitle = true };
        using var client = host.CreateClient();
        await System.IO.File.WriteAllTextAsync(host.Robots, "User-agent: *\nDisallow: /\n");
        var run = await RunAsync(host, "onpage.title.exists");
        Assert.Equal(30, run.HealthScore);

        var detail = await client.GetFromJsonAsync<JsonElement>($"{Runs}/{run.Id}");
        var blocker = Assert.Single(detail.GetProperty("metrics").GetProperty("blockers").EnumerateArray());
        Assert.Equal("RobotsDisallowAll", blocker.GetProperty("reason").GetString());
        Assert.Equal(1, blocker.GetProperty("siteId").GetInt32());
        foreach (var query in new[] { "?categories=OnPage", "?categories=OnPage&siteId=1" })
        {
            var dashboard = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/dashboard" + query);
            var item = dashboard.GetProperty("items")[0];
            Assert.Equal(30, item.GetProperty("healthScore").GetDecimal());
            Assert.Equal(1, item.GetProperty("metrics").GetProperty("blockers").GetArrayLength());
            Assert.Equal(30, dashboard.GetProperty("sites")[0].GetProperty("items")[0].GetProperty("healthScore").GetDecimal());
        }
        Assert.Contains("robots.txt blocks the whole site. The score is limited to 30%",
            await client.GetStringAsync($"{Runs}/{run.Id}/export?format=md"));
        Assert.Contains("1:RobotsDisallowAll", await client.GetStringAsync($"{Runs}/{run.Id}/export"));
        await using var scope = host.Services.CreateAsyncScope();
        Assert.Equal(30, (await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditSnapshots.SingleAsync()).HealthScore);
    }

    [Fact]
    public async Task OpenSiteKeepsItsScoreNextToAClosedOne()
    {
        await using var host = new TestHost { HasTitle = true, MultiSite = true };
        using var client = host.CreateClient();
        await System.IO.File.WriteAllTextAsync(host.Robots, "User-agent: *\nDisallow: /\n");
        // The second site has no server. Its pages are never requested by this check, so it stays open.
        var run = await RunAsync(host, "umbraco.cultures.domains-map");
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var metrics = await RunMetrics.GetAsync(db, run.Id, default);
        Assert.Equal(1, Assert.Single(metrics!.Blockers).SiteId);
        Assert.False(metrics.Capped);
        var scores = (await db.AuditSnapshots.ToListAsync()).GroupBy(s => s.SiteId).ToDictionary(g => g.Key, g => g.Max(s => s.HealthScore));
        Assert.True(scores[1] <= 30);
    }

    [Fact]
    public async Task AuditAddsAtMostOneRequestPerDomain()
    {
        var requests = new System.Collections.Concurrent.ConcurrentBag<string>();
        await using var host = new TestHost
        {
            ObserveRequest = (http, next) => { requests.Add(http.Request.Path); return next(http); }
        };
        using var client = host.CreateClient();
        await RunAsync(host, "onpage.title.exists");
        Assert.Equal(["/1", "/2", "/3", "/robots.txt"], requests.Order());
        requests.Clear();
        await RunAsync(host, "onpage.title.exists", "tech.robots.exists", "schema.organization");
        Assert.Equal(["/1", "/2", "/3", "/robots.txt"], requests.Order());
    }

    [Fact]
    public async Task MissingSiteMarkupIsReportedOnce()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        var run = await RunAsync(host, "schema.organization", "schema.website");
        var rows = await RowsAsync(client, run.Id);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.Equal(("Failed", "Site"), (r.Status, r.Scope));
            Assert.EndsWith("/1", r.Message);
        });
        using var response = await client.PostAsync(TestHost.Api + "/page/2?culture=en-US", null);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        var markup = page.GetProperty("results").EnumerateArray().Single(r => r.GetProperty("checkId").GetString() == "schema.organization");
        Assert.EndsWith("/1", markup.GetProperty("message").GetString());
    }

    [Fact]
    public async Task RecommendationsAreSeparateAndFree()
    {
        await using var host = new TestHost { HasTitle = true };
        using var client = host.CreateClient();
        var run = await RunAsync(host, "onpage.title.exists", "onpage.title.length");
        Assert.Equal(100, run.HealthScore);
        Assert.Equal(3, run.FailedChecks);
        Assert.Equal(3, (await RowsAsync(client, run.Id, "&target=Recommendation")).Count);
        Assert.Equal(3, (await RowsAsync(client, run.Id, "&priority=R")).Count);
        Assert.Equal(3, (await RowsAsync(client, run.Id, "&severity=Recommendation")).Count);
        Assert.Empty(await RowsAsync(client, run.Id, "&target=Developer"));
        Assert.Equal(new[] { 0, 0, 0, 0, 3 }, (await client.GetFromJsonAsync<RunDetailDto>($"{Runs}/{run.Id}"))!.PriorityCounts!);
        Assert.Contains("## Recommendations (3)", await client.GetStringAsync($"{Runs}/{run.Id}/export?format=md"));
    }

    private static TestHost WithTypes(Action<ProfileOptions>? configure = null) => new()
    {
        HasTitle = true,
        ServicesSetup = services =>
        {
            var type = Substitute.For<IContentType>();
            type.Alias.Returns("landing");
            var types = Substitute.For<IContentTypeService>();
            types.GetAll().Returns([type]);
            services.AddSingleton(types);
            if (configure != null) services.Configure(configure);
        }
    };

    [Fact]
    public async Task SavedProfileAppliesToTheNextRun()
    {
        await using var host = WithTypes(o => o.DocumentTypes["landing"] = "article");
        using var client = host.CreateClient();
        string[] checks = ["onpage.title.exists", "content.author.present", "content.thin"];
        var before = await RunAsync(host, checks);
        Assert.Equal(6, before.FailedChecks);
        Assert.All(await RowsAsync(client, before.Id), r => Assert.Equal("article", r.Profile));

        using (var saved = await client.PutAsync(Profiles + "?type=landing&profile=Contact", null))
            Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        var settings = await client.GetFromJsonAsync<JsonElement>(Profiles);
        Assert.Equal("contact", settings.GetProperty("saved").GetProperty("landing").GetString());
        Assert.Equal("article", settings.GetProperty("file").GetProperty("landing").GetString());

        var after = await RunAsync(host, checks);
        Assert.Equal((100m, 0, 3), (after.HealthScore, after.FailedChecks, after.TotalChecks));
        var rows = await RowsAsync(client, after.Id, "&status=NotApplicable");
        Assert.Equal(6, rows.Count);
        Assert.All(rows, r => Assert.Equal(("contact", "Not applicable to the contact profile"), (r.Profile, r.Message)));
        Assert.Equal(100, (await client.GetFromJsonAsync<RunDetailDto>($"{Runs}/{after.Id}"))!.Coverage);

        using (var page = await client.PostAsync(TestHost.Api + "/page/2?culture=en-US", null)) page.EnsureSuccessStatusCode();
        var widget = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/page/2?culture=en-US");
        Assert.Equal("contact", widget.GetProperty("profile").GetString());
        Assert.Equal("NotApplicable", widget.GetProperty("results").EnumerateArray()
            .Single(r => r.GetProperty("checkId").GetString() == "content.thin").GetProperty("status").GetString());

        using (var removed = await client.PutAsync(Profiles + "?type=landing&profile=", null))
            Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(6, (await RunAsync(host, checks)).FailedChecks);
    }

    [Fact]
    public async Task ProfileSettingsRequirePermissionAndKnownValues()
    {
        await using var host = WithTypes();
        using var client = host.CreateClient();
        foreach (var (query, value) in new[] { ("?type=landing&profile=typo", "'typo'"), ("?type=ghost&profile=home", "'ghost'") })
        {
            using var response = await client.PutAsync(Profiles + query, null);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(value, await response.Content.ReadAsStringAsync());
        }
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        using var denied = await client.PutAsync(Profiles + "?type=landing&profile=home", null);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "settings");
        using var allowed = await client.PutAsync(Profiles + "?type=landing&profile=home", null);
        Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
    }

    [Fact]
    public async Task DamagedOrOutdatedMappingsDoNotStopTheAudit()
    {
        await using var host = WithTypes();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        foreach (var (type, json) in new[] { ("landing", "{broken"), ("deleted", "\"home\""), ("old", "\"removed\"") })
            db.Add(new AuditSetting { Id = Guid.NewGuid(), Key = "Profiles." + type, ValueJson = json });
        await db.SaveChangesAsync();
        await host.Services.GetRequiredService<DocumentProfiles>().LoadAsync(db, default);
        var run = await RunAsync(host, "onpage.title.exists");
        Assert.Equal(AuditRunStatus.Completed, run.Status);
        Assert.All(await RowsAsync(client, run.Id), r => Assert.Equal("default", r.Profile));
    }

    [Fact]
    public async Task RichTextCanBeMappedToTheBodyOnly()
    {
        IPropertyType Property(string alias, string editor)
        {
            var property = Substitute.For<IPropertyType>();
            property.Alias.Returns(alias);
            property.PropertyEditorAlias.Returns(editor);
            return property;
        }
        var type = Substitute.For<IContentType>();
        type.Alias.Returns("landing");
        IPropertyType[] properties = [Property("intro", "Umbraco.TextBox"), Property("article", "Umbraco.RichText"), Property("date", "Umbraco.DateTime")];
        type.CompositionPropertyTypes.Returns(properties);
        var types = Substitute.For<IContentTypeService>();
        types.GetAll().Returns([type]);
        await using var host = new TestHost { ServicesSetup = s => s.AddSingleton(types).AddSingleton<Backoffice.Controllers.FieldOverrides>() };
        using var client = host.CreateClient();
        const string url = TestHost.Api + "/settings/fields?type=landing&culture=*";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, new { heading = new[] { "article" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, new { body = new[] { "date" } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(url, new { heading = new[] { "intro" }, body = new[] { "article" } })).StatusCode);
        var fields = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/settings/fields");
        Assert.Equal(["intro"], fields.GetProperty("types").GetProperty("landing").EnumerateArray().Select(a => a.GetString()!));
        Assert.Equal(["article", "intro"], fields.GetProperty("body").GetProperty("landing").EnumerateArray().Select(a => a.GetString()!));
    }

    private static async Task<string> SaveAsync(HttpClient client, string name, object definition, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = await client.PutAsJsonAsync($"{Profiles}/definitions/{name}", definition);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"{response.StatusCode}: {text}");
        return text;
    }

    [Fact]
    public async Task ACustomProfileChangesChecksThresholdsAndSeverity()
    {
        await using var host = WithTypes();
        using var client = host.CreateClient();
        await SaveAsync(client, "promo", new
        {
            exclude = new[] { "content.author.present" }, thresholds = new { MinContentWords = 1 },
            severities = new Dictionary<string, string> { ["onpage.description.exists"] = "Info" }
        });
        using (var assigned = await client.PutAsync(Profiles + "?type=landing&profile=promo", null))
            Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        var run = await RunAsync(host, "content.author.present", "content.thin", "onpage.description.exists");
        var rows = await RowsAsync(client, run.Id);
        Assert.All(rows, r => Assert.Equal("promo", r.Profile));
        Assert.All(rows, r => Assert.Equal(r.CheckId switch
        {
            "content.author.present" => "NotApplicable", "content.thin" => "Passed", _ => "Failed"
        }, r.Status));
        Assert.All(rows.Where(r => r.CheckId == "onpage.description.exists"), r => Assert.Equal(("Info", "P3"), (r.Severity, r.Priority)));

        using (var page = await client.PostAsync(TestHost.Api + "/page/2?culture=en-US", null)) page.EnsureSuccessStatusCode();
        var widget = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/page/2?culture=en-US");
        Assert.Equal("Info", widget.GetProperty("results").EnumerateArray()
            .Single(r => r.GetProperty("checkId").GetString() == "onpage.description.exists").GetProperty("severity").GetString());

        // A profile in use stays. The message names the types to change first.
        using (var used = await client.DeleteAsync(Profiles + "/definitions/PROMO"))
        {
            Assert.Equal(HttpStatusCode.Conflict, used.StatusCode);
            Assert.Contains("landing", await used.Content.ReadAsStringAsync());
        }
        using (var released = await client.PutAsync(Profiles + "?type=landing&profile=", null)) released.EnsureSuccessStatusCode();
        using (var deleted = await client.DeleteAsync(Profiles + "/definitions/PROMO")) Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using (var again = await client.DeleteAsync(Profiles + "/definitions/promo")) Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }

    [Fact]
    public async Task AChangedSuppliedProfileCanBeRestoredWhileInUse()
    {
        await using var host = WithTypes(o =>
        {
            o.DocumentTypes["landing"] = "contact";
            o.Definitions["contact"] = new ProfileDefinition { Exclude = ["content.thin"] };
        });
        using var client = host.CreateClient();
        async Task<JsonElement> ContactAsync() => (await client.GetFromJsonAsync<JsonElement>(Profiles)).GetProperty("profiles")
            .EnumerateArray().Single(p => p.GetProperty("name").GetString() == "contact");
        Assert.Equal("Configuration", (await ContactAsync()).GetProperty("source").GetString());
        await SaveAsync(client, "Contact", new { exclude = Array.Empty<string>() });
        var changed = await ContactAsync();
        Assert.Equal(("Settings", 0), (changed.GetProperty("source").GetString(), changed.GetProperty("exclude").GetArrayLength()));
        using (var restored = await client.DeleteAsync(Profiles + "/definitions/contact")) Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        Assert.Equal(1, (await ContactAsync()).GetProperty("exclude").GetArrayLength());
        var checks = (await client.GetFromJsonAsync<JsonElement>(Profiles)).GetProperty("checks").EnumerateArray().ToArray();
        Assert.Contains(checks, c => c.GetProperty("id").GetString() == "content.thin" && c.GetProperty("severity").GetString() == "Warning");
        // Only page checks belong to a profile.
        Assert.DoesNotContain(checks, c => c.GetProperty("id").GetString() == "tech.robots.exists");
    }

    [Fact]
    public async Task InvalidDefinitionsAreRejected()
    {
        await using var host = WithTypes();
        using var client = host.CreateClient();
        const HttpStatusCode bad = HttpStatusCode.BadRequest;
        Assert.Contains("content.typo", await SaveAsync(client, "promo", new { exclude = new[] { "content.typo" } }, bad));
        Assert.Contains("Words", await SaveAsync(client, "promo", new { thresholds = new Dictionary<string, int> { ["Words"] = 1 } }, bad));
        Assert.Contains("Urgent", await SaveAsync(client, "promo", new { severities = new Dictionary<string, string> { ["content.thin"] = "Urgent" } }, bad));
        Assert.Contains("7", await SaveAsync(client, "promo", new { severities = new Dictionary<string, string> { ["content.thin"] = "7" } }, bad));
        Assert.Contains("tech.robots.exists", await SaveAsync(client, "promo", new { severities = new Dictionary<string, string> { ["tech.robots.exists"] = "Info" } }, bad));
        await SaveAsync(client, new string('x', 51), new { }, bad);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        await SaveAsync(client, "promo", new { }, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ADamagedDefinitionDoesNotStopTheAudit()
    {
        await using var host = WithTypes();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        foreach (var (name, json) in new[] { ("broken", "{"), ("empty", "null"), ("old", """{"Exclude":["content.removed"],"Severities":{"content.removed":"Info"}}""") })
            db.Add(new AuditSetting { Id = Guid.NewGuid(), Key = "ProfileDefinitions." + name, ValueJson = json });
        db.Add(new AuditSetting { Id = Guid.NewGuid(), Key = "Profiles.landing", ValueJson = "\"old\"" });
        await db.SaveChangesAsync();
        await host.Services.GetRequiredService<DocumentProfiles>().LoadAsync(db, default);
        using var client = host.CreateClient();
        Assert.All(await RowsAsync(client, (await RunAsync(host, "onpage.title.exists")).Id), r => Assert.Equal("old", r.Profile));
    }

    [Fact]
    public async Task StoredV2ReportStaysAsItWas()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var registry = scope.ServiceProvider.GetRequiredService<IAuditCheckRegistry>();
        var run = new AuditRun { Id = Guid.NewGuid(), Status = AuditRunStatus.Completed, StartedAtUtc = DateTime.UtcNow.AddDays(-1), FinishedAtUtc = DateTime.UtcNow.AddDays(-1) };
        AuditRunCheckResult Row(string id, AuditCategory category, AuditSeverity severity, AuditStatus status, int? document = null) => new()
        {
            Id = Guid.NewGuid(), AuditRunId = run.Id, CheckId = id, Category = category, Severity = severity, Status = status,
            Message = "stored message", PageUrl = "https://example.test/", DocumentId = document
        };
        AuditRunCheckResult[] rows =
        [
            Row("onpage.title.length", AuditCategory.OnPage, AuditSeverity.Warning, AuditStatus.Failed, 1),
            Row("onpage.title.exists", AuditCategory.OnPage, AuditSeverity.Critical, AuditStatus.Passed, 1),
            Row("tech.robots.ai-crawlers", AuditCategory.Technical, AuditSeverity.Info, AuditStatus.Failed)
        ];
        var scoring = new AuditScoring(registry, 2);
        scoring.Add(rows);
        db.Add(run);
        RunMetrics.Apply(db, new RunState(), run, scoring.Finish());
        RunMetrics.MarkScope(db, run, true);
        db.AddRange(rows);
        db.AddRange(rows.Select(r => new ResultScope(r.Id, run.Id, 1, "en-US") { SourceRootId = 1 }));
        await db.SaveChangesAsync();

        var stored = await client.GetFromJsonAsync<RunDetailDto>($"{Runs}/{run.Id}");
        Assert.Equal((2, 71.43m), (stored!.ScoreVersion, stored.HealthScore));
        Assert.All(await RowsAsync(client, run.Id), r => Assert.Equal("stored message", r.Message));
        var part = (await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/dashboard?categories=OnPage")).GetProperty("items")[0];
        Assert.Equal((2, 76.92m), (part.GetProperty("scoreVersion").GetInt32(), part.GetProperty("healthScore").GetDecimal()));
        var site = (await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/dashboard?categories=OnPage&categories=Technical"))
            .GetProperty("sites")[0].GetProperty("items")[0];
        Assert.Equal((2, 71.43m), (site.GetProperty("scoreVersion").GetInt32(), site.GetProperty("healthScore").GetDecimal()));
        var widget = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/page/1?culture=en-US");
        Assert.Equal((2, 76.92m), (widget.GetProperty("scoreVersion").GetInt32(), widget.GetProperty("healthScore").GetDecimal()));

        var next = await RunAsync(host, "onpage.title.exists");
        Assert.True((await client.GetFromJsonAsync<AuditDiffDto>($"{Runs}/{next.Id}/diff/{run.Id}"))!.DifferentScoreVersions);
    }

    [Fact]
    public async Task PreviewProfilesRemainReadableWithoutRewritingSettings()
    {
        await using var host = WithTypes();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var id = Guid.NewGuid();
        db.Add(new AuditSetting { Id = id, Key = "ProfileDefinition.preview",
            ValueJson = """{"Severities":{"content.thin":"Recommendation"}}""" });
        await db.SaveChangesAsync();
        await host.Services.GetRequiredService<DocumentProfiles>().LoadAsync(db, default);
        var profile = (await client.GetFromJsonAsync<JsonElement>(Profiles)).GetProperty("profiles")
            .EnumerateArray().Single(p => p.GetProperty("name").GetString() == "preview");
        Assert.Equal(id, profile.GetProperty("revision").GetGuid());
        Assert.Equal("Recommendation", profile.GetProperty("severities").GetProperty("content.thin").GetString());
        Assert.Equal("ProfileDefinition.preview", (await db.AuditSettings.SingleAsync(r => r.Id == id)).Key);
    }

    [Fact]
    public async Task ProfileEditsAreVersionedAndDoNotRewriteHistory()
    {
        await using var host = WithTypes();
        using var client = host.CreateClient();
        var url = Profiles + "/definitions/special";
        var definition = new { Thresholds = new Dictionary<string, int> { ["MinContentWords"] = 100 },
            Severities = new Dictionary<string, string> { ["content.thin"] = "Recommendation" } };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(Profiles + "/definitions/home?revision=" + Guid.NewGuid(), definition)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, new { exclude = new[] { "bad" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, new { severities = new { bad = "Info" } })).StatusCode);
        var created = await client.PutAsJsonAsync(url, definition);
        created.EnsureSuccessStatusCode();
        static Guid Revision(JsonElement response) => response.GetProperty("profiles").EnumerateArray()
            .Single(p => p.GetProperty("name").GetString() == "special").GetProperty("revision").GetGuid();
        var revision = Revision(await client.GetFromJsonAsync<JsonElement>(Profiles));
        (await client.PutAsync(Profiles + "?type=landing&profile=special", null)).EnsureSuccessStatusCode();
        var snapshot = host.Services.GetRequiredService<DocumentProfiles>().Current;
        var before = await RunAsync(host, "content.thin", "onpage.title.exists");
        Assert.Equal(100m, before.HealthScore);
        var update = url + "?revision=" + revision;
        definition.Severities["content.thin"] = "Critical";
        var changed = await client.PutAsJsonAsync(update, definition);
        changed.EnsureSuccessStatusCode();
        Assert.Equal(AuditSeverity.Recommendation, snapshot.For("landing").Severities["content.thin"]);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(update, definition)).StatusCode);
        var after = await RunAsync(host, "content.thin", "onpage.title.exists");
        Assert.True(after.HealthScore < before.HealthScore);
        Assert.Equal(100m, (await client.GetFromJsonAsync<RunDetailDto>($"{Runs}/{before.Id}"))!.HealthScore);
        Assert.Equal("Different", (await client.GetFromJsonAsync<AuditDiffDto>($"{Runs}/{after.Id}/diff/{before.Id}"))!.ConfigurationWarning);
        var remove = url + "?revision=" + Revision(await client.GetFromJsonAsync<JsonElement>(Profiles));
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync(remove)).StatusCode);
        (await client.PutAsync(Profiles + "?type=landing&profile=", null)).EnsureSuccessStatusCode();
        (await client.DeleteAsync(remove)).EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(url, definition)).StatusCode);
    }

    [Theory]
    [InlineData("product", 3, 3)]
    [InlineData("article", 3, 3)]
    [InlineData("home", 0, 6)]
    public async Task AssignedSchemaIntentOverridesGenericAliases(string profile, int failures, int excluded)
    {
        await using var host = WithTypes(o => o.DocumentTypes["landing"] = profile);
        using var client = host.CreateClient();
        var run = await RunAsync(host, "schema.article", "schema.product");
        Assert.Equal(failures, run.FailedChecks);
        Assert.Equal(excluded, (await RowsAsync(client, run.Id, "&status=NotApplicable")).Count);
    }
}
