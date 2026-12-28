using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class CharsetCheckTests() : AuditCheckTestBase(new CharsetCheck())
{
    protected override AuditContext Passing() => WithHtml("<meta charset=utf-8>");

    protected override AuditContext Failing() => WithHtml(new string(' ', 1024) + "<meta charset=utf-8>");
}
