using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;

internal static class UmbracoFixture
{
    internal static AuditContext Site(IServiceCollection services) =>
        AuditContextBuilder.Multilingual("", services);

    internal static IContent PublishedNode(int id = 1)
    {
        var node = Substitute.For<IContent>();
        node.Id.Returns(id);
        node.Published.Returns(true);
        node.ContentType.Alias.Returns("article");
        return node;
    }

    internal static IProperty Property(string alias, string text)
    {
        var value = Substitute.For<IPropertyValue>();
        value.PublishedValue.Returns(text);
        var property = Substitute.For<IProperty>();
        property.Alias.Returns(alias);
        property.Values.Returns(new[] { value });
        property.GetValue(published: true).Returns(text);
        return property;
    }

    internal static IContentService ContentService(params IContent[] nodes)
    {
        var service = Substitute.For<IContentService>();
        service.GetPagedDescendants(-1, 0, 500, out Arg.Any<long>()).Returns(call =>
        {
            call[3] = nodes.LongLength;
            return nodes;
        });
        return service;
    }

    internal static IMedia Image(int id)
    {
        var image = Substitute.For<IMedia>();
        image.Id.Returns(id);
        image.ContentType.Alias.Returns("Image");
        return image;
    }

    internal static IMediaService MediaService(params IMedia[] items)
    {
        var service = Substitute.For<IMediaService>();
        service.GetPagedChildren(-1, 0, 10000, out Arg.Any<long>()).Returns(call =>
        {
            call[3] = items.LongLength;
            return items;
        });
        return service;
    }
}
