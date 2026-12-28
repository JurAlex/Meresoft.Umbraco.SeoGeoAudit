using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class ChunkabilityCheckTests() : AuditCheckTestBase(new ChunkabilityCheck())
{
    protected override AuditContext Passing() => WithHtml($"<main><p>{new string('a', 600)}</p></main>");

    protected override AuditContext Failing() => WithHtml($"<main><p>{new string('a', 601)}</p></main>");
}
