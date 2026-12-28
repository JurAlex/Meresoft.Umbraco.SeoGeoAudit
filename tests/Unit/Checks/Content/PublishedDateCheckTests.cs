using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class PublishedDateCheckTests() : AuditCheckTestBase(new PublishedDateCheck())
{
    protected override AuditContext Passing() => WithHtml("<meta property='article:published_time' content='2025-03-01'>");

    protected override AuditContext Failing() => WithHtml("<meta property='article:published_time' content='unknown'>");
}
