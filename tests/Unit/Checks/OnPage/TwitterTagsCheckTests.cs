using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class TwitterTagsCheckTests() : AuditCheckTestBase(new TwitterTagsCheck())
{
    protected override AuditContext Passing() => WithHtml("<meta name='twitter:title' content='Title'><meta name='twitter:card' content='summary'><meta name='twitter:description' content='Intro'>");

    protected override AuditContext Failing() => WithHtml("<meta name='twitter:title' content='Title'><meta name='twitter:card' content='summary'>");
}
