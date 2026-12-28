using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Geo;

public sealed class LlmsTxtExistsCheckTests() : AuditCheckTestBase(new LlmsTxtExistsCheck())
{
    protected override AuditContext Passing() => WithHttpResponse(HttpStatusCode.OK, "# Example");

    protected override AuditContext Failing() => WithHttpResponse(HttpStatusCode.NotFound, "");
}
