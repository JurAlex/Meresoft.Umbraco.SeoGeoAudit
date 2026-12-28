using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class ImagesAltEmptyCheckTests() : AuditCheckTestBase(new ImagesAltEmptyCheck())
{
    protected override AuditContext Passing() => WithHtml("<footer><img src='/a' alt=''></footer>");

    protected override AuditContext Failing() => WithHtml("<img src='/a' alt=''>");
}
