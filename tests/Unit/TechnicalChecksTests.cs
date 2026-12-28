using System.Net;
using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

/// <summary>Exercises technical checks with local HTTP responses.</summary>
public sealed class TechnicalChecksTests
{
    [Fact]
    public void RegistrationProvidesTwentyDistinctTransientChecks()
    {
        var services = new ServiceCollection().AddTechnicalChecks();
        services.Should().HaveCount(20).And.OnlyContain(s => s.Lifetime == ServiceLifetime.Transient);
        using var provider = services.BuildServiceProvider();
        var checks = provider.GetServices<IAuditCheck>().ToList();
        checks.Should().OnlyHaveUniqueItems(c => c.Id);
        checks.Should().OnlyContain(c => !c.AutoFixable);
    }

    [Theory]
    [InlineData("robots.valid", "# comment\n\nBad line", "line 3")]
    [InlineData("robots.ai-crawlers", "User-agent: ClaudeBot\nUser-agent: Other\nDisallow: / # all", "ClaudeBot")]
    [InlineData("robots.ai-crawlers", "User-agent: *\nDisallow: /", "GPTBot")]
    [InlineData("robots.sitemap-link", "User-agent: *", "missing Sitemap")]
    [InlineData("sitemap.valid", "<urlset/>", "namespace")]
    [InlineData("sitemap.valid", "<broken>", "invalid")]
    [InlineData("canonical.self", "<link rel=canonical href='/other'>", "non-self")]
    [InlineData("canonical.conflict", "<link rel=canonical href='/a'><meta property='og:url' content='/b'>", "conflicting")]
    [InlineData("meta-robots.noindex", "<meta name=Robots content='NoIndex,Follow'>", "noindex")]
    [InlineData("meta-robots.follow", "<a href='/page' rel='ugc NOFOLLOW'>Page</a>", "nofollow")]
    [InlineData("https.mixed-content", "<img src='http://example.org/a.png'>", "mixed content")]
    [InlineData("hreflang.reciprocal", "<link rel=alternate hreflang=fr href='/fr'>", "not reciprocated")]
    public async Task DetectsViolation(string id, string body, string message)
    {
        var result = await RunAsync(id, _ => body);
        result.Status.Should().Be(AuditStatus.Failed, result.Message);
        result.Message.Should().Contain(message);
    }

    [Theory]
    [InlineData(1, AuditStatus.Passed)]
    [InlineData(2, AuditStatus.Failed)]
    public async Task IndexBloatRequiresMoreThanFivePercent(int blocked, AuditStatus expected)
    {
        var locations = Enumerable.Range(1, 20).Select(i => $"<url><loc>https://example.org/{i}</loc></url>");
        var result = await RunAsync("sitemap.index-bloat", path => path switch
        {
            "/sitemap.xml" => "<sitemapindex><sitemap><loc>https://example.org/sub.xml</loc></sitemap></sitemapindex>",
            "/sub.xml" => $"<urlset>{string.Concat(locations)}</urlset>",
            _ => int.Parse(path[1..]) <= blocked ? "<meta name=robots content=noindex>" : ""
        });
        result.Status.Should().Be(expected, result.Message);
    }

    private static async Task<CheckResult> RunAsync(string id, Func<string, string> body)
    {
        using var provider = new ServiceCollection().AddTechnicalChecks().BuildServiceProvider();
        using var http = new HttpClient(new Handler(body));
        var check = provider.GetServices<IAuditCheck>().Single(c => c.Id == "tech." + id);
        return await check.ExecuteAsync(new AuditContext
        {
            Http = http, Url = "https://example.org/en", SiteDomain = "https://example.org",
            Culture = "en", Services = provider, Thresholds = new Dictionary<string, string>()
        }, default);
    }

    private sealed class Handler(Func<string, string> body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(body(request.RequestUri!.AbsolutePath))
            });
    }
}
