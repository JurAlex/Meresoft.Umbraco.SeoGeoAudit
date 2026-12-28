using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class JsBlockingCheckTests() : AuditCheckTestBase(new JsBlockingCheck())
{
    protected override AuditContext Passing() => WithHtml("<head><script src='/app.js' defer></script></head>");

    protected override AuditContext Failing() => WithHtml("<head><script src='/app.js'></script></head>");
}
