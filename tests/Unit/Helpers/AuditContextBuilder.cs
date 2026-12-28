using System.Net;
using System.Text;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models.PublishedContent;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;

public static class AuditContextBuilder
{
    public const string PageUrl = "https://example.test/page";
    public const string OtherPageMap = "<urlset><url><loc>https://example.test/other</loc></url></urlset>";

    public static AuditContext Empty() => WithHtml("");

    public static AuditContext WithHtml(string html) => WithHttpResponse(HttpStatusCode.OK, html);

    public static AuditContext WithHttpResponse(HttpStatusCode status, string body) =>
        Create(_ => Response(body, "text/html", status));

    public static AuditContext WithRobotsTxt(string content) => Create(_ => Response(content, "text/plain"));

    public static AuditContext WithSitemap(string xml) => Create(_ => Response(xml, "application/xml"));

    public static AuditContext WithOtherPage(string current, string other, HttpStatusCode status = HttpStatusCode.OK) =>
        Create(request => request.RequestUri!.AbsolutePath switch
        {
            "/sitemap.xml" => Response(OtherPageMap, "application/xml"),
            "/page" => Response(current),
            "/other" => Response(other, "text/html", status),
            _ => throw new InvalidOperationException("Unexpected URL: " + request.RequestUri)
        });

    public static HttpResponseMessage Response(string body, string type = "text/html",
        HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, type) };

    public static AuditContext NetworkError() => Create(_ => throw new HttpRequestException("Test network failure"));

    public static AuditContext Multilingual(string html, IServiceCollection? services = null)
    {
        return Create(_ => Response(html), services, MultilingualPage());
    }

    public static IPublishedContent MultilingualPage()
    {
        var page = Substitute.For<IPublishedContent>();
        page.Id.Returns(1);
        page.Path.Returns("-1,1");
        page.Cultures.Returns(new Dictionary<string, PublishedCultureInfo>
        {
            ["en-US"] = new("en-US", "Home", "home", DateTime.UnixEpoch),
            ["fr-FR"] = new("fr-FR", "Accueil", "accueil", DateTime.UnixEpoch)
        });
        return page;
    }

    public static AuditContext Create(Func<HttpRequestMessage, HttpResponseMessage> handler,
        IServiceCollection? services = null, IPublishedContent? page = null, string url = PageUrl) => new()
    {
        Url = url,
        SiteDomain = new Uri(url).GetLeftPart(UriPartial.Authority),
        Culture = "en-US",
        Page = page,
        Services = (services ?? new ServiceCollection()).BuildServiceProvider(),
        Http = new HttpClient(new MockHttpHandler { Handler = handler }),
        Thresholds = new Dictionary<string, string>()
    };
}
