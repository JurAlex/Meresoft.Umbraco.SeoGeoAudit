using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Microsoft.Extensions.Options;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class EditorFieldsTests
{
    [Fact]
    public async Task SettingsOfferOnlyCompatibleChoicesAndSaveJustTheSelectedLanguage()
    {
        var property = Substitute.For<IPropertyType>();
        property.Alias.Returns("body");
        property.PropertyEditorAlias.Returns("Umbraco.RichText");
        var type = Substitute.For<IContentType>();
        type.Alias.Returns("article");
        type.CompositionPropertyTypes.Returns([property]);
        var documents = Substitute.For<IContentTypeService>();
        documents.GetAll().Returns([type]);
        await using var host = new TestHost { ServicesSetup = services =>
        {
            services.AddSingleton(documents);
            services.AddSingleton<FieldOverrides>();
            services.AddSingleton<IOptions<PropertyMappingOptions>>(sp => sp.GetRequiredService<FieldOverrides>());
        }};
        using var client = host.CreateClient();
        const string fields = TestHost.Api + "/settings/fields";
        const string url = fields + "?type=article&culture=en-US";
        var choices = (await client.GetFromJsonAsync<JsonElement>(fields)).GetProperty("choices").GetProperty("article");
        Assert.Equal("body", choices.GetProperty("text")[0].GetString());
        Assert.Empty(choices.GetProperty("updatedDate").EnumerateArray());
        var invalid = await client.PutAsJsonAsync(url, new { updatedDate = new[] { "body" } });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var mapping = new { text = new[] { "body" } };
        (await client.PutAsJsonAsync(url, mapping)).EnsureSuccessStatusCode();
        var options = host.Services.GetRequiredService<IOptions<PropertyMappingOptions>>().Value;
        Assert.Equal(["body"], options.Resolve("article", "en-US").Text);
        Assert.Empty(options.Resolve("article", "fr-FR").Text);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(url, mapping)).StatusCode);
    }
}
