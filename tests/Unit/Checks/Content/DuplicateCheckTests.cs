using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class DuplicateCheckTests() : AuditCheckTestBase(new DuplicateCheck())
{
    protected override AuditContext Passing() => WithOtherPage(Article, "<main>Fresh snow covered the hills at sunrise</main>");

    protected override AuditContext Failing() => WithOtherPage(Article, Article.ToUpperInvariant());

    private const string Article = "<main>Summer winds carried the seeds across the valley</main>";
}
