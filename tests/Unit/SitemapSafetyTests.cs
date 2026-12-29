using System.Xml;
using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

/// <summary>Sitemaps come from the audited site and may not expand entities or grow without bounds.</summary>
public sealed class SitemapSafetyTests
{
    private const string Ns = "xmlns='http://www.sitemaps.org/schemas/sitemap/0.9'";
    private const string WithDtd = "<!DOCTYPE urlset [<!ENTITY page 'https://example.test/other'>]>" +
        "<urlset " + Ns + "><url><loc>&page;</loc></url></urlset>";

    private static async Task<List<string>> ReadAsync(AuditContext ctx)
    {
        var urls = new List<string>();
        await foreach (var url in TechnicalHelpers.SitemapUrlsAsync(ctx, default)) urls.Add(url);
        return urls;
    }

    [Fact]
    public async Task SitemapWithDtdIsRejected()
    {
        var ctx = AuditContextBuilder.WithSitemap(WithDtd);
        var result = await new SitemapValidCheck().ExecuteAsync(ctx, default);
        result.Status.Should().Be(AuditStatus.Failed);
        result.Message.Should().StartWith("sitemap.xml invalid").And.Contain("DTD");
        await Assert.ThrowsAsync<XmlException>(() => ReadAsync(ctx));
        (await new HttpStatus4xxCheck().ExecuteAsync(ctx, default)).Status.Should().Be(AuditStatus.Error);
    }

    [Theory]
    [InlineData(TechnicalHelpers.MaxSitemapFiles - 1, true)]
    [InlineData(TechnicalHelpers.MaxSitemapFiles, false)]
    public async Task IndexIsLimitedByFileCount(int children, bool accepted)
    {
        var requests = 0;
        var ctx = AuditContextBuilder.Create(request =>
        {
            requests++;
            var path = request.RequestUri!.AbsolutePath;
            // Every location is listed twice, because repeated files count once.
            var body = path == "/sitemap.xml"
                ? $"<sitemapindex {Ns}>{string.Concat(Enumerable.Range(0, children * 2).Select(i => $"<sitemap><loc>https://example.test/map{i % children}.xml</loc></sitemap>"))}</sitemapindex>"
                : $"<urlset {Ns}><url><loc>https://example.test{path}/page</loc></url></urlset>";
            return AuditContextBuilder.Response(body, "application/xml");
        });
        if (accepted)
        {
            (await ReadAsync(ctx)).Should().HaveCount(children);
            requests.Should().Be(children + 1);
        }
        else
        {
            (await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(ctx))).Message.Should().Contain("500");
            requests.Should().Be(1);
        }
    }
}
