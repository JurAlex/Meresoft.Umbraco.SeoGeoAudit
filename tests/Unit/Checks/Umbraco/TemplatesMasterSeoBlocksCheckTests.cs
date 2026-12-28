using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.UmbracoFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Umbraco;

public sealed class TemplatesMasterSeoBlocksCheckTests() : AuditCheckTestBase(new TemplatesMasterSeoBlocksCheck())
{
    protected override AuditContext Passing() => Layout("<title>Guide</title>");

    protected override AuditContext Failing() => Layout("");

    protected override AuditContext Error() => Site(new ServiceCollection());

    private static AuditContext Layout(string title)
    {
        var template = Substitute.For<ITemplate>();
        template.Alias.Returns("master");
        template.Content.Returns($"""
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width">
                <meta name="description" content="City guide">
                {title}
            </head>
            """);
        var service = Substitute.For<ITemplateService>();
        service.GetAllAsync(Arg.Any<string[]>()).Returns(new[] { template }.AsEnumerable());
        return Site(new ServiceCollection().AddSingleton(service));
    }
}
