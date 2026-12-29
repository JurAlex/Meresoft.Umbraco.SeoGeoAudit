using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models.PublishedContent;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class FindingClassificationTests
{
    [Theory]
    [InlineData(AuditSeverity.Critical, "P1")]
    [InlineData(AuditSeverity.Warning, "P2")]
    [InlineData(AuditSeverity.Info, "P3")]
    public void OnlyFailuresHavePriority(AuditSeverity severity, string priority)
    {
        Assert.Equal(priority, FindingClassification.Priority(AuditStatus.Failed, severity));
        foreach (var status in new[] { AuditStatus.Skipped, AuditStatus.Passed, AuditStatus.Error })
            Assert.Null(FindingClassification.Priority(status, severity));
    }

    [Theory]
    [InlineData("Published", false, "metaTitle")]
    [InlineData("Not rendered", false, null)]
    [InlineData("", false, null)]
    [InlineData("", true, "metaTitle")]
    public async Task EditorActionNeedsEvidence(string value, bool confirmed, string? expected)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Meresoft:SeoGeoAudit:RenderedFields:article:metaTitle"] = confirmed.ToString();
        var page = Substitute.For<IPublishedContent>();
        page.ContentType.Alias.Returns("article");
        var field = Substitute.For<IPublishedProperty>();
        field.GetValue("en-US").Returns(value);
        page.GetProperty("metaTitle").Returns(field);
        var ctx = AuditContextBuilder.Create(_ => AuditContextBuilder.Response("<title>Published</title>"),
            new ServiceCollection().AddOptions().AddSingleton<IConfiguration>(config), page);
        using var http = ctx.Http;
        Assert.Equal(expected, await FindingClassification.EditorFieldAsync(ctx, "onpage.title.length", default));
        Assert.Null(await FindingClassification.EditorFieldAsync(ctx, "unknown", default));
    }
}
