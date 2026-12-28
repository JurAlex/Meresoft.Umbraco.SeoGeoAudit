using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Geo;

public sealed class TopicDepthCheckTests() : AuditCheckTestBase(new TopicDepthCheck())
{
    protected override AuditContext Passing() => Site(3);

    protected override AuditContext Failing() => Site(2);

    private static AuditContext Site(int related)
    {
        var links = Enumerable.Range(1, related)
            .Select(i => $"<url><loc>https://example.test/{i}</loc></url>");
        var sitemap = $"<urlset>{string.Concat(links)}<url><loc>https://example.test/1</loc></url></urlset>";
        return Create(request => request.RequestUri!.AbsolutePath switch
        {
            "/sitemap.xml" => Response(sitemap, "application/xml"),
            "/page" => Response("<title>Travel Guide</title>"),
            var path => Response($"<title>City travel guide {path}</title>")
        });
    }
}
