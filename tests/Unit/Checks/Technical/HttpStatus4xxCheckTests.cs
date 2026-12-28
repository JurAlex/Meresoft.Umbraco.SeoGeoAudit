using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class HttpStatus4xxCheckTests() : AuditCheckTestBase(new HttpStatus4xxCheck())
{
    protected override AuditContext Passing() => WithOtherPage("", "");

    protected override AuditContext Failing() => WithOtherPage("", "", HttpStatusCode.NotFound);
}
