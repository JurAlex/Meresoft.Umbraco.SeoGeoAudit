using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class ImagesAltMissingCheckTests() : AuditCheckTestBase(new ImagesAltMissingCheck())
{
    protected override AuditContext Passing() => WithHtml("<img src='/a' role=presentation>");

    protected override AuditContext Failing() => WithHtml("<img src='/a'>");
}
