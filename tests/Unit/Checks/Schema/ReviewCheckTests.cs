using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Schema;

public sealed class ReviewCheckTests() : AuditCheckTestBase(new ReviewCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <script type="application/ld+json">
            [{"@type":"Review","author":"Ada","reviewRating":{"ratingValue":5}},{"@type":"AggregateRating","ratingValue":5,"reviewCount":3}]
            </script>
            """);

    protected override AuditContext Failing() =>
        WithHtml("""
            <script type="application/ld+json">
            [{"@type":"Review","author":"Ada","reviewRating":{"ratingValue":5}},{"@type":"AggregateRating","ratingValue":5}]
            </script>
            """);
}
