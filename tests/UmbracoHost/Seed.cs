using Umbraco.Cms.Core;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.ContentEditing;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Core.Web;

internal static class Seed
{
    internal static async Task InstallAsync(IServiceProvider sp, Uri origin, CancellationToken ct)
    {
        using var context = sp.GetRequiredService<IUmbracoContextFactory>().EnsureUmbracoContext();
        var admin = Constants.Security.SuperUserKey;
        var groups = sp.GetRequiredService<IUserGroupService>();
        var administrators = await groups.GetAsync("admin") ?? throw new InvalidOperationException("No administrator group.");
        var types = sp.GetRequiredService<IContentTypeService>();
        const string alias = "auditPage";
        if (types.Get(alias) != null) return;
        // A new installation opens the section to administrators. An upgrade leaves the groups as they are.
        var upgraded = Environment.GetEnvironmentVariable("SEOGEO_TEST_UPGRADE") == "1";
        if (administrators.AllowedSections.Contains("SeoGeoAudit") == upgraded)
            throw new InvalidOperationException($"Unexpected section access of administrators. Upgrade: {upgraded}.");
        if (upgraded)
        {
            administrators.AddAllowedSection("SeoGeoAudit");
            var update = await groups.UpdateAsync(administrators, admin);
            if (!update.Success) throw new InvalidOperationException($"Section assignment failed: {update.Status}");
        }
        var languages = sp.GetRequiredService<ILanguageService>();
        if (!(await languages.CreateAsync(new Language("fr-FR", "French"), admin)).Success)
            throw new InvalidOperationException("Language creation failed.");
        var helper = sp.GetRequiredService<IShortStringHelper>();
        var template = new Template(helper, "Audit Page", alias)
        {
            Content = """
            @inherits Umbraco.Cms.Web.Common.Views.UmbracoViewPage
            <!doctype html><html><head><title>@Model.Name</title></head><body><h1>@Model.Name</h1></body></html>
            """
        };
        var templates = sp.GetRequiredService<ITemplateService>();
        if (!(await templates.CreateAsync(template, admin)).Success) throw new InvalidOperationException("Template creation failed.");
        var type = new ContentType(helper, -1) { Name = "Audit Page", Alias = alias, AllowedAsRoot = true,
            Variations = ContentVariation.Culture, AllowedTemplates = [template] };
        type.SetDefaultTemplate(template);
        if (!(await types.CreateAsync(type, admin)).Success) throw new InvalidOperationException("Document type creation failed.");
        type.AllowedContentTypes = [new ContentTypeSort(type.Key, 0, alias)];
        if (!(await types.UpdateAsync(type, admin)).Success) throw new InvalidOperationException("Document hierarchy failed.");
        var content = sp.GetRequiredService<IContentService>();
        var domains = sp.GetRequiredService<IDomainService>();
        var alpha = 0;
        foreach (var slug in new[] { "alpha", "beta" })
        {
            var root = Publish(slug, -1);
            var result = await domains.UpdateDomainsAsync(root.Key, new DomainsUpdateModel
            {
                DefaultIsoCode = "en-US",
                Domains = new[] { "en-US", "fr-FR" }.Select(culture => new DomainModel
                    { IsoCode = culture, DomainName = $"http://{origin.Authority}/{slug}-{culture[..2]}" })
            });
            if (!result.Success) throw new InvalidOperationException($"Domains failed: {result.Status}");
            if (slug != "alpha") continue;
            alpha = root.Id;
            Publish("about", root.Id);
        }

        IContent Publish(string title, int parent)
        {
            ct.ThrowIfCancellationRequested();
            var page = content.Create(title, parent, type);
            page.TemplateId = template.Id;
            page.SetCultureName(title, "en-US");
            page.SetCultureName(title + " français", "fr-FR");
            if (!content.Save(page).Success || !content.Publish(page, ["en-US", "fr-FR"]).Success)
                throw new InvalidOperationException("Publishing failed for " + title);
            return page;
        }

        var media = sp.GetRequiredService<IMediaService>();
        var image = media.CreateMedia("Audit image", -1, "Image");
        using var file = new MemoryStream(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        image.SetValue(sp.GetRequiredService<MediaFileManager>(), sp.GetRequiredService<MediaUrlGeneratorCollection>(),
            helper, sp.GetRequiredService<IContentTypeBaseServiceProvider>(), "umbracoFile", "pixel.png", file);
        if (!media.Save(image).Success) throw new InvalidOperationException("Media creation failed.");

        var editor = await groups.GetAsync("editor") ?? throw new InvalidOperationException("No editor group.");
        await CreateUserAsync(Database.Require("SEOGEO_TEST_EDITOR"), editor.Key);
        // The section and one site, without any claims from the host.
        var reviewers = new UserGroup(helper) { Name = "Alpha reviewers", Alias = "alphaReviewers", StartContentId = alpha };
        reviewers.AddAllowedSection("content");
        reviewers.AddAllowedSection("SeoGeoAudit");
        var group = await groups.CreateAsync(reviewers, admin);
        if (!group.Success) throw new InvalidOperationException($"Reviewer group failed: {group.Status}");
        await CreateUserAsync("reviewer@example.test", group.Result.Key);

        async Task CreateUserAsync(string email, Guid userGroup)
        {
            var users = sp.GetRequiredService<IUserService>();
            var created = await users.CreateAsync(admin, new UserCreateModel
                { Name = email, UserName = email, Email = email, UserGroupKeys = new HashSet<Guid> { userGroup } }, true);
            if (!created.Success) throw new InvalidOperationException($"User creation failed: {created.Status}");
            var changed = await users.ChangePasswordAsync(admin, new ChangeUserPasswordModel
                { UserKey = created.Result.CreatedUser!.Key, NewPassword = Database.Require("SEOGEO_TEST_PASSWORD") });
            if (!changed.Success) throw new InvalidOperationException($"User password failed: {changed.Status}");
        }
    }
}
