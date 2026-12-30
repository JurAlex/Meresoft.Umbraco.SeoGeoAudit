using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class ProblemsTests
{
    private static TestHost Host(SqlServerDatabase? database = null) => new()
    {
        ConfigureDatabase = database == null ? null : o => o.UseSqlServer(database.Connection),
        ServicesSetup = services =>
        {
            var article = Substitute.For<ITemplate>();
            article.Name.Returns("Article page");
            var templates = Substitute.For<ITemplateService>();
            templates.GetAsync(Arg.Any<int>()).Returns((ITemplate?)null);
            templates.GetAsync(10).Returns(article);
            services.AddSingleton(templates);
        }
    };

    private sealed class Seed(AuditDbContext db, Guid run)
    {
        private int page;

        public void Add(string check, string? type, int? template, int failed, int passed = 0, AuditStatus status = AuditStatus.Failed,
            AuditSeverity severity = AuditSeverity.Warning, int site = 1, AuditCategory category = AuditCategory.OnPage, string? url = null)
        {
            for (var i = 0; i < failed + passed; i++)
            {
                var row = new AuditRunCheckResult
                {
                    Id = Guid.NewGuid(), AuditRunId = run, CheckId = check, Category = category, Severity = severity,
                    Status = i < failed ? status : AuditStatus.Passed, DocumentId = ++page, PageUrl = url ?? $"https://site.test/{type}/{page}"
                };
                db.Add(row);
                db.Add(new ResultScope(row.Id, run, site, "en-US") { DocumentType = type, TemplateId = template });
            }
        }
    }

    private static async Task<Guid> CreateAsync(AuditDbContext db, Action<Seed> fill)
    {
        var id = Guid.NewGuid();
        db.Add(new AuditRun { Id = id, Status = AuditRunStatus.Completed, SiteId = 1 });
        fill(new Seed(db, id));
        await db.SaveChangesAsync();
        return id;
    }

    [Fact]
    public Task ProblemsAreGroupedWithTheirCause() => GroupsAsync(null);

    [SqlServerFact]
    public async Task ProblemsAreGroupedOnSqlServer()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await GroupsAsync(database);
    }

    private static async Task GroupsAsync(SqlServerDatabase? database)
    {
        await using var host = Host(database);
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var id = await CreateAsync(db, seed =>
        {
            // Every page of two templates, and the only page of a third one.
            seed.Add("onpage.lang.attribute", "article", 10, 5, severity: AuditSeverity.Critical);
            seed.Add("onpage.lang.attribute", "product", 11, 4, severity: AuditSeverity.Critical);
            seed.Add("onpage.lang.attribute", "home", 12, 1, severity: AuditSeverity.Critical);
            // One template: 9 of 10 pages.
            seed.Add("onpage.title.length", "article", 10, 9, 1);
            seed.Add("onpage.title.length", "product", 11, 0, 4);
            // Scattered pages, and a template with too few pages to blame it.
            seed.Add("onpage.h1.exists", "article", 10, 3, 7);
            seed.Add("onpage.h1.exists", "contact", null, 2);
            // Recorded before document types were stored.
            seed.Add("onpage.viewport", null, null, 6);
            seed.Add("onpage.og.tags", "article", 10, 2, status: AuditStatus.Error);
            seed.Add("onpage.charset", "article", 10, 0, 5);
            seed.Add("onpage.twitter.tags", "article", 10, 4, status: AuditStatus.NotApplicable);
        });

        var path = $"{TestHost.Api}/runs/{id}/problems/groups?by=";
        var repeated = await CreateAsync(db, seed => seed.Add("onpage.title.length", "article", 10, 2, url: "https://site.test/same"));
        var duplicate = Assert.Single((await client.GetFromJsonAsync<PageResponse<FindingGroup>>(
            $"{TestHost.Api}/runs/{repeated}/problems/groups?by=template&priority=P2"))!.Items);
        Assert.Equal((1, 2), (duplicate.Pages, duplicate.Occurrences));
        var pages = (await client.GetFromJsonAsync<PageResponse<FindingGroup>>(path + "page&page=2&pageSize=3"))!;
        Assert.Equal(32, pages.Total);
        Assert.Equal(3, pages.Items.Count);
        Assert.All(pages.Items, g => Assert.Equal(1, g.Pages));
        var types = (await client.GetFromJsonAsync<PageResponse<FindingGroup>>(path + "documentType&status=Error"))!;
        Assert.Equal("article", Assert.Single(types.Items).DocumentType);
        var templates = (await client.GetFromJsonAsync<PageResponse<FindingGroup>>(path + "template&checkId=onpage.title.length"))!;
        var template = Assert.Single(templates.Items);
        Assert.Equal(("Article page", 9, 9), (template.Template, template.Pages, template.Occurrences));
        Assert.Empty((await client.GetFromJsonAsync<PageResponse<FindingGroup>>(path + "page&url=unknown"))!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path + "other")).StatusCode);
        var report = (await client.GetFromJsonAsync<ProblemsResponse>($"{TestHost.Api}/runs/{id}/problems"))!.Items;

        Assert.Equal(["onpage.lang.attribute", "onpage.title.length", "onpage.viewport", "onpage.h1.exists", "onpage.og.tags"],
            report.Select(p => p.CheckId));
        Assert.Equal([10, 9, 6, 5, 2], report.Select(p => p.Count));
        Assert.Equal(["Layout", "Template", null, "Pages", "Pages"], report.Select(p => p.Cause));
        Assert.Equal("P1", report[0].Priority);
        Assert.Equal("Page", report[0].Scope);
        Assert.Equal(3, report[0].PlaceCount);
        Assert.Equal(new ProblemPlace("article", 10, "Article page", 9, 10), Assert.Single(report[1].Places));
        Assert.Equal(new ProblemPlace("product", 11, "Template #11", 4, 4), report[0].Places[1]);
        Assert.Contains(new ProblemPlace("contact", 0, null, 2, 2), report[3].Places);
        Assert.Empty(report[2].Places);
        Assert.Equal("Error", report[4].Status);
        Assert.Null(report[4].Priority);

        // The page list of a place contains exactly its pages.
        async Task<int> Count(string filter) =>
            (await client.GetFromJsonAsync<PageResponse<RunResultDto>>($"{TestHost.Api}/runs/{id}/results?{filter}"))!.Total;
        Assert.Equal(9, await Count("checkId=onpage.title.length&status=Failed&documentType=article&templateId=10"));
        Assert.Equal(2, await Count("checkId=onpage.h1.exists&status=Failed&documentType=contact&templateId=0"));

        // Filters.
        async Task<string[]> Checks(string filter) =>
            (await client.GetFromJsonAsync<ProblemsResponse>($"{TestHost.Api}/runs/{id}/problems?{filter}"))!.Items.Select(p => p.CheckId).ToArray();
        Assert.Equal(["onpage.lang.attribute"], await Checks("severity=Critical"));
        Assert.Equal(["onpage.h1.exists"], await Checks("url=/contact/"));
        Assert.Empty(await Checks("categories=Schema"));
        Assert.Equal(5, (await Checks("siteId=1&categories=OnPage")).Length);
    }

    [Fact]
    public async Task ProblemsRespectAccess()
    {
        await using var host = Host();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var id = await CreateAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), seed => seed.Add("onpage.h1.exists", "article", 10, 1));
        var path = $"{TestHost.Api}/runs/{id}/problems";
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{TestHost.Api}/runs/{Guid.NewGuid()}/problems")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "reader");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path + "?siteId=3")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "other");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task AuditsRecordTheDocumentTypeAndTemplateOfPages()
    {
        await using var host = Host();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        await service.RunAsync(new AuditOptions { Full = true, OnlyChecks = ["onpage.h1.exists", "tech.robots.exists"] });
        await service.AuditPageAsync(1, "en-US");
        var rows = await (from r in db.AuditRunCheckResults join s in db.Set<ResultScope>() on r.Id equals s.ResultId
                          select new { r.CheckId, s.DocumentType, s.TemplateId }).ToListAsync();
        Assert.Equal(4, rows.Count(r => r.CheckId == "onpage.h1.exists"));
        Assert.All(rows.Where(r => r.CheckId == "onpage.h1.exists"), r => Assert.Equal(("landing", 1), (r.DocumentType, r.TemplateId)));
        Assert.All(rows.Where(r => r.CheckId == "tech.robots.exists"), r => Assert.Null(r.DocumentType));
    }
}
