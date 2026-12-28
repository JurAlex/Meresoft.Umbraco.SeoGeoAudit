using NSubstitute;
using Umbraco.Cms.Core.Models.PublishedContent;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Schema;

public sealed class ArticleCheckTests() : AuditCheckTestBase(new ArticleCheck())
{
    protected override AuditContext Passing() =>
        ArticlePage("""
            <script type="application/ld+json">
            {"@type":"BlogPosting"}
            </script>
            """);

    protected override AuditContext Failing() =>
        ArticlePage("""
            <script type="application/ld+json">
            {"@type":"WebPage"}
            </script>
            """);

    protected override AuditContext Error() =>
        Create(_ => throw new HttpRequestException("Test network failure"), page: ArticleNode());

    private static AuditContext ArticlePage(string html) => Create(_ => Response(html), page: ArticleNode());

    private static IPublishedContent ArticleNode()
    {
        var node = Substitute.For<IPublishedContent>();
        node.ContentType.Alias.Returns("blogPost");
        return node;
    }
}
