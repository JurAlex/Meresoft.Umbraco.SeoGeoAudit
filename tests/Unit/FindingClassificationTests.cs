using Meresoft.Umbraco.SeoGeoAudit.Configuration;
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
            new ServiceCollection().AddSingleton<IConfiguration>(config), page);
        using var http = ctx.Http;
        Assert.Equal(expected, await FindingClassification.EditorFieldAsync(ctx, "onpage.title.length", default));
        Assert.Null(await FindingClassification.EditorFieldAsync(ctx, "unknown", default));
    }

    [Theory]
    [InlineData("onpage.images.alt-empty", "Alt", "Umbraco.TextBox")]
    [InlineData("onpage.links.broken-internal", "Links", "Umbraco.MultiUrlPicker")]
    [InlineData("onpage.headings.empty", "Headings", "Umbraco.RichText")]
    [InlineData("content.thin", "Text", "Umbraco.RichText")]
    [InlineData("content.author.present", "Author", "Umbraco.TextBox")]
    [InlineData("content.published-date", "PublishedDate", "Umbraco.DateTime")]
    [InlineData("content.updated-date", "UpdatedDate", "Umbraco.DateTimePicker")]
    [InlineData("onpage.og.tags", "OpenGraph", "Umbraco.MediaPicker3")]
    [InlineData("content.nap-consistency", "Contacts", "Umbraco.TextArea")]
    [InlineData("schema.product", "Schema", "Umbraco.TextArea")]
    public async Task OnlyAnExplicitCompatibleBindingInThisCultureQualifies(string id, string name, string editor)
    {
        var page = Substitute.For<IPublishedContent>();
        page.ContentType.Alias.Returns("landing");
        var field = Substitute.For<IPublishedProperty>();
        field.PropertyType.EditorAlias.Returns(editor);
        page.GetProperty("body").Returns(field);
        var binding = new PropertyAliases();
        typeof(PropertyAliases).GetProperty(name)!.SetValue(binding, new string[] { "body" });
        var cultures = new Dictionary<string, PropertyAliases> { ["fr-FR"] = binding };
        var ctx = AuditContextBuilder.Create(_ => throw new InvalidOperationException(),
            new ServiceCollection().Configure<PropertyMappingOptions>(o => o.Types["landing"] = cultures), page);
        using var http = ctx.Http;
        Assert.Null(await FindingClassification.EditorFieldAsync(ctx, id, default));
        cultures["*"] = binding;
        Assert.Equal("body", await FindingClassification.EditorFieldAsync(ctx, id, default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            FindingClassification.EditorFieldAsync(ctx, id, new CancellationToken(true)));
        field.PropertyType.EditorAlias.Returns("Unsupported");
        Assert.Null(await FindingClassification.EditorFieldAsync(ctx, id, default));
        page.GetProperty("body").Returns(_ => throw new InvalidOperationException());
        Assert.Null(await FindingClassification.EditorFieldAsync(ctx, id, default));
    }
}
