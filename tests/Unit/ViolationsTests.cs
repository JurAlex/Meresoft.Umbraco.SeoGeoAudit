using System.Net;
using System.Text.Json;
using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Xunit;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class ViolationsTests
{
    private sealed record Item(string Target, string? Note);
    private sealed record List(int Total, bool Complete, Item[] Items);

    private static List Read(CheckResult result)
    {
        result.Status.Should().Be(AuditStatus.Failed);
        return JsonDocument.Parse(result.DetailsJson!).RootElement.GetProperty("violations")
            .Deserialize<List>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static string Images(int count, Func<int, string> attributes) =>
        string.Concat(Enumerable.Range(1, count).Select(i => $"<img {attributes(i)}>"));

    [Fact]
    public async Task EveryViolationOfThePageIsListed()
    {
        var result = await new ImagesAltMissingCheck().ExecuteAsync(WithHtml(Images(7, i => $"src='/{i}.png'")), default);
        var list = Read(result);
        list.Total.Should().Be(7);
        list.Complete.Should().BeTrue();
        list.Items.Select(i => i.Target).Should().Equal(Enumerable.Range(1, 7).Select(i => $"/{i}.png"));
        result.Message.Should().Be($"Image missing alt: /1.png on {PageUrl} (and 6 more)");
    }

    [Fact]
    public async Task SingleViolationKeepsItsMessage()
    {
        var result = await new ImagesAltMissingCheck().ExecuteAsync(WithHtml("<img src='/1.png'><img src='/2.png' alt='Two'>"), default);
        Read(result).Total.Should().Be(1);
        result.Message.Should().Be($"Image missing alt: /1.png on {PageUrl}");
    }

    [Fact]
    public async Task ListIsLimitedButTheCountIsNot()
    {
        var list = Read(await new ImagesAltMissingCheck().ExecuteAsync(WithHtml(Images(120, i => $"src='/{i}.png'")), default));
        list.Total.Should().Be(120);
        list.Complete.Should().BeTrue();
        list.Items.Should().HaveCount(50);
    }

    [Fact]
    public async Task RepeatedElementIsOneViolation()
    {
        var list = Read(await new ImagesAltMissingCheck().ExecuteAsync(WithHtml(Images(5, _ => "src='/same.png'")), default));
        list.Total.Should().Be(1);
    }

    [Fact]
    public async Task LongAddressesAreShortened()
    {
        var inline = "data:image/png;base64," + new string('A', 5000);
        var list = Read(await new ImagesAltMissingCheck().ExecuteAsync(WithHtml($"<img src='{inline}'>"), default));
        list.Items.Single().Target.Length.Should().Be(500);
    }

    [Fact]
    public async Task ChecksWithRequestsStopAtTheLimit()
    {
        var calls = 0;
        var ctx = Create(r =>
        {
            if (r.RequestUri!.AbsolutePath == "/page") return Response(Images(80, i => $"src='/{i}.png'"));
            calls++;
            var image = Response("");
            image.Content.Headers.ContentLength = 400 * 1024;
            return image;
        });
        var result = await new ImagesOversizedCheck().ExecuteAsync(ctx, default);
        var list = Read(result);
        calls.Should().Be(50);
        (list.Total, list.Complete).Should().Be((50, false));
        list.Items[0].Note.Should().Be("400 KB");
        result.Message.Should().EndWith("(and at least 49 more)");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureAfterAViolationKeepsTheFinding(bool timeout)
    {
        var ctx = Create(r => r.RequestUri!.AbsolutePath switch
        {
            "/sitemap.xml" => Response("<urlset><url><loc>https://example.test/a</loc></url><url><loc>https://example.test/b</loc></url></urlset>", "application/xml"),
            "/a" => Response("", status: HttpStatusCode.NotFound),
            _ => timeout ? throw new OperationCanceledException() : throw new HttpRequestException("down")
        });
        var result = await new HttpStatus4xxCheck().ExecuteAsync(ctx, default);
        var list = Read(result);
        (list.Total, list.Complete).Should().Be((1, false));
        list.Items.Single().Should().Be(new Item("https://example.test/a", "HTTP 404"));
        result.Message.Should().EndWith("(the rest could not be checked)");
        if (timeout) result.Exception.Should().BeNull();
        else result.Exception.Should().BeOfType<HttpRequestException>();
    }

    [Fact]
    public async Task FailureBeforeAnyViolationIsStillAnError()
    {
        var ctx = Create(r => r.RequestUri!.AbsolutePath == "/sitemap.xml" ? Response(OtherPageMap, "application/xml")
            : throw new HttpRequestException("down"));
        (await new HttpStatus4xxCheck().ExecuteAsync(ctx, default)).Status.Should().Be(AuditStatus.Error);
    }

    public static TheoryData<IAuditCheck, string, string[]> OtherChecks => new()
    {
        { new ImagesAltEmptyCheck(), "<img src='/a' alt=''><img src='/b' alt=''>", ["/a", "/b"] },
        { new LinksNofollowInternalCheck(), "<a rel=nofollow href='/a'>One</a><a rel=nofollow href='/b'>Two</a>", ["/a", "/b"] },
        { new LinksAnchorsCheck(), "<a href='/a'>here</a><a href='/b'></a>", ["/a", "/b"] },
        { new HeadingsEmptyCheck(), "<h1></h1><h2></h2><h2> </h2>", ["H1", "H2", "H2"] },
        { new HeadingsHierarchyCheck(), "<h1>A</h1><h3>B</h3><h1>C</h1><h4>D</h4>", ["H1 -> H3", "H1 -> H4"] },
        { new ImagesDimensionsCheck(), "<img src='/a'><img src='/b'>", ["/a", "/b"] },
        { new ImagesLazyCheck(), "<footer><img src='/a'><img src='/b'></footer>", ["/a", "/b"] },
        { new HttpsMixedContentCheck(), "<img src='http://x.test/a'><script src='http://x.test/b'></script>", ["http://x.test/a", "http://x.test/b"] },
        { new HreflangReciprocalCheck(), "<link rel=alternate hreflang=fr href='/fr'><link rel=alternate hreflang=de href='/de'>",
            ["https://example.test/fr", "https://example.test/de"] }
    };

    [Theory]
    [MemberData(nameof(OtherChecks))]
    public async Task ElementChecksListEveryViolation(IAuditCheck check, string html, string[] targets)
    {
        var ctx = Create(r => Response(r.RequestUri!.AbsolutePath == "/page" ? html : ""));
        Read(await check.ExecuteAsync(ctx, default)).Items.Select(i => i.Target).Should().Equal(targets);
    }
}
