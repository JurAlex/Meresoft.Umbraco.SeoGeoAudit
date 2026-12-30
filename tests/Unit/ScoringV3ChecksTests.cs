using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

/// <summary>One cause produces one finding, and optional advice carries no weight.</summary>
public sealed class ScoringV3ChecksTests
{
    private const string Description = "<meta name=description content='Example summary of the page'>";

    private static readonly IReadOnlyList<IAuditCheck> Checks =
        new ServiceCollection().AddSeoGeoAuditChecks().BuildServiceProvider().GetServices<IAuditCheck>().ToArray();

    private static async Task<Dictionary<string, CheckResult>> RunAsync(AuditContext ctx, params string[] prefixes)
    {
        using var http = ctx.Http;
        var results = new Dictionary<string, CheckResult>();
        foreach (var check in Checks.Where(c => prefixes.Any(p => c.Id.StartsWith(p, StringComparison.Ordinal))))
            results[check.Id] = await check.ExecuteAsync(ctx, default);
        return results;
    }

    [Theory]
    [InlineData("onpage.h1.", "<title>Example</title>" + Description)]
    [InlineData("onpage.title.", "<h1>Example</h1>" + Description)]
    [InlineData("onpage.description.", "<title>Example</title><h1>Example</h1>")]
    public async Task MissingElementIsReportedOnce(string family, string html)
    {
        var results = await RunAsync(AuditContextBuilder.WithHtml(html), family);
        var failed = Assert.Single(results, r => r.Value.Status == AuditStatus.Failed);
        Assert.Equal(family + "exists", failed.Key);
        Assert.All(results.Where(r => r.Key != failed.Key), r =>
        {
            Assert.Equal(AuditStatus.NotApplicable, r.Value.Status);
            Assert.False(string.IsNullOrWhiteSpace(r.Value.Message));
        });
    }

    [Fact]
    public async Task ChecksThatReadTheTitleIgnoreAPageWithoutOne()
    {
        var depth = await RunAsync(AuditContextBuilder.WithHtml("<h1>Example</h1>"), "geo.topic-depth");
        Assert.Equal(AuditStatus.NotApplicable, depth["geo.topic-depth"].Status);
        // The title has nothing to agree with when both other elements are missing.
        var position = await RunAsync(AuditContextBuilder.WithHtml("<title>Example</title>"), "onpage.title.keyword-position");
        Assert.Equal(AuditStatus.NotApplicable, position["onpage.title.keyword-position"].Status);
    }

    [Theory]
    [InlineData("<meta name=robots content='index, nofollow'>", null, "tech.meta-robots.follow")]
    [InlineData("<meta name=robots content=none>", null, "tech.meta-robots.follow,tech.meta-robots.noindex")]
    [InlineData("", "googlebot: nofollow", "tech.meta-robots.follow")]
    [InlineData("", "max-image-preview:none", "")]
    [InlineData("", "index, max-image-preview: none", "")]
    [InlineData("<a href='/other' rel=nofollow>Other page</a>", null, "onpage.links.nofollow-internal")]
    public async Task DirectivesAndLinksAreReportedSeparately(string html, string? header, string expected)
    {
        var ctx = AuditContextBuilder.Create(_ =>
        {
            var response = AuditContextBuilder.Response(html);
            if (header != null) response.Headers.TryAddWithoutValidation("X-Robots-Tag", header);
            return response;
        });
        var results = await RunAsync(ctx, "tech.meta-robots", "onpage.links.nofollow-internal");
        Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries),
            results.Where(r => r.Value.Status == AuditStatus.Failed).Select(r => r.Key).Order());
    }

    [Fact]
    public async Task CrawlerAccessHasOneCheck()
    {
        var results = await RunAsync(AuditContextBuilder.WithRobotsTxt("User-agent: GPTBot\nDisallow: /"), "geo.ai-crawlers", "tech.robots");
        Assert.Equal("geo.ai-crawlers.allowed", Assert.Single(results,
            r => r.Value.Status == AuditStatus.Failed && r.Value.Message!.Contains("GPTBot")).Key);
        Assert.DoesNotContain(Checks, c => c.Id == "tech.robots.ai-crawlers");
        Assert.False(CheckScopes.Retired("tech.robots.ai-crawlers"));
    }

    [Fact]
    public void OptionalAdviceAndSiteMarkupHaveTheExpectedLevels()
    {
        string[] advice =
        [
            "content.faq.block", "content.question-headings", "geo.llms-txt.exists", "geo.llms-txt.valid", "geo.quotes.data-backed",
            "geo.structured-summary", "geo.topic-depth", "onpage.description.length", "onpage.links.broken-external", "onpage.og.image",
            "onpage.title.length", "tech.host.www", "tech.http.soft-404", "tech.links.depth", "tech.links.inbound", "tech.links.orphans",
            "tech.url.trailing-slash", "umbraco.media.unused"
        ];
        Assert.Equal(advice, Checks.Where(c => c.Severity == AuditSeverity.Recommendation).Select(c => c.Id).Order(StringComparer.Ordinal));
        Assert.Equal(CheckScope.Root, CheckScopes.For("schema.organization"));
        Assert.Equal(CheckScope.Root, CheckScopes.For("schema.website"));
        Assert.Equal("R", FindingClassification.Priority(AuditStatus.Failed, AuditSeverity.Recommendation));
        Assert.Null(FindingClassification.Priority(AuditStatus.NotApplicable, AuditSeverity.Critical));
    }
}
