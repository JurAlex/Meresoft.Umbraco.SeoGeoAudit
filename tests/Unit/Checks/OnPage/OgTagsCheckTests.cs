using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class OgTagsCheckTests() : AuditCheckTestBase(new OgTagsCheck())
{
    protected override AuditContext Passing() => WithHtml("<meta property='og:title' content='Title'><meta property='og:description' content='Intro'><meta property='og:image' content='/image.png'>");

    protected override AuditContext Failing() => WithHtml("<meta property='og:title' content='Title'><meta property='og:description' content='Intro'>");
}
