using System.Security.Claims;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Meresoft.Umbraco.SeoGeoAudit.Checks;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Data.Repositories;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Reporting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Web;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Loopback host with the plugin's API, repositories and a three-document Umbraco 17 content tree.</summary>
public sealed class TestHost : WebApplicationFactory<TestHost>
{
    public const string Api = "/umbraco/management/api/v1/seogeoaudit";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("seo-audit-");
    public string Robots => Path.Combine(root.FullName, "robots.txt");
    public readonly System.Collections.Concurrent.ConcurrentBag<string> Messages = [];
    public bool HasTitle { get; set; }
    public bool HasHeading { get; set; } = true;

    public bool PathBinding { get; init; }
    public bool SharedHost { get; init; }
    public bool ServiceTree { get; init; }
    public bool MultiSite { get; init; }
    public Action<SeoGeoAuditOptions>? OptionsSetup { get; init; }
    public Action<IServiceCollection>? ServicesSetup { get; init; }
    public readonly System.Collections.Concurrent.ConcurrentBag<string> PsiCalls = [];
    public Action<DbContextOptionsBuilder>? ConfigureDatabase { get; init; }
    public Func<HttpContext, RequestDelegate, Task>? ObserveRequest { get; init; }
    public int PageCount { get; init; } = 3;
    public string[] ExcludedPaths { get; init; } = [];
    public bool AlternateCulture { get; init; }
    public bool AlternateDomain { get; init; }
    public Func<int, CancellationToken, Task>? BeforePage { get; init; }
    public Action? OnCrawl { get; init; }
    public int TimeoutMinutes { get; init; } = 60;

    private global::Umbraco.Cms.Core.Models.Membership.IUser? user;

    public TestHost() => UseKestrel(0);

    public global::Umbraco.Cms.Core.Sync.IServerMessenger Servers { get; } = Substitute.For<global::Umbraco.Cms.Core.Sync.IServerMessenger>();

    /// <summary>Gives the current Umbraco user the section and start nodes. The token "member" adds no claims.</summary>
    public void SignIn(bool section, params int[] startNodes)
    {
        user!.AllowedSections.Returns(section ? ["content", "SeoGeoAudit"] : ["content"]);
        user.StartContentIds.Returns(startNodes);
    }

    // Playwright launches this same isolated host and closes stdin when the test ends.
    public static async Task Main(string[] args)
    {
        if (args is not ["--e2e"]) return;
        await using var host = new TestHost();
        using var client = host.CreateClient();
        Console.WriteLine($"AUDIT_URL={client.BaseAddress}");
        await Console.In.ReadLineAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseContentRoot(root.FullName).UseWebRoot(root.FullName);

    protected override IHostBuilder CreateHostBuilder() => Host.CreateDefaultBuilder()
        .ConfigureLogging(log => log.AddProvider(new Capture(Messages)).SetMinimumLevel(LogLevel.Warning)
            .AddFilter<Capture>("Meresoft", LogLevel.Trace))
        .ConfigureWebHostDefaults(web => web.ConfigureServices(Register).Configure(Configure));

    private static string Origin(IServiceProvider services) =>
        services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single().TrimEnd('/');

    private void Register(IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(RunsController).Assembly);
        services.AddAuthentication("test").AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, TestAuth>("test", null)
            // Umbraco signs browsers in with a cookie. Only endpoints that ask for this scheme accept it.
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, TestAuth>(Constants.Security.BackOfficeAuthenticationType, null);
        services.AddAuthorization(o => o.AddPolicy("BackOfficeAccess", p => p.AddAuthenticationSchemes("test").RequireAuthenticatedUser().RequireClaim("backoffice")));
        SectionEntryPoint.AddPolicies(services);
        services.AddSingleton<Security.SiteRunGate>();
        services.AddSingleton<SettingsOverrides>();
        services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<Configuration.ProfileOptions>, Configuration.ProfileOptionsValidator>();
        services.AddSingleton<DocumentProfiles>();
        services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(
            new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        services.AddSingleton<Integrations.GoogleSearchConsole.GoogleSearchConsoleClient>();
        services.AddScoped<Integrations.BusinessProfile.BusinessProfileClient>();
        if (TimeoutMinutes >= 5) services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<SeoGeoAuditOptions>, Configuration.SeoGeoAuditOptionsValidator>();
        var security = Substitute.For<IBackOfficeSecurityAccessor>();
        security.BackOfficeSecurity!.CurrentUser!.Id.Returns(42);
        services.AddSingleton(security);
        user = security.BackOfficeSecurity.CurrentUser;
        services.AddSingleton(global::Umbraco.Cms.Core.Cache.AppCaches.Disabled);
        var entities = Substitute.For<IEntityService>();
        entities.GetAllPaths(Arg.Any<global::Umbraco.Cms.Core.Models.UmbracoObjectTypes>(), Arg.Any<int[]>()).Returns(call =>
            call.ArgAt<int[]>(1).Select(id => new global::Umbraco.Cms.Core.Models.Entities.TreeEntityPath
                { Id = id, Path = id == 1 || MultiSite && id == 3 ? $"-1,{id}" : $"-1,1,{id}" }));
        services.AddSingleton(entities);
        services.AddSingleton(Servers);
        services.AddSingleton(sp => new global::Umbraco.Cms.Core.Cache.DistributedCache(Servers,
            new(() => [ActivatorUtilities.CreateInstance<Configuration.SettingsCacheRefresher>(sp)])));
        services.AddDbContext<AuditDbContext>(ConfigureDatabase ?? (o => o.UseInMemoryDatabase(root.Name)));
        services.AddSingleton(sp => new AuditDatabase(sp.GetRequiredService<IConfiguration>()) { Ready = true });
        services.AddScoped<RunState>();
        services.AddSingleton<RunActivity>();
        services.AddSingleton<ILeaseStore, FreeLease>();
        services.AddSingleton<AuditScheduler>();
        services.AddScoped<IAuditRunRepository, AuditRunRepository>();
        services.AddScoped<ICheckResultRepository, CheckResultRepository>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<Diagnostics.AuditHealthCheck>();
        services.AddScoped<IReportingService, ReportingService>();
        services.AddScoped<Crawler>();
        services.AddHttpContextAccessor();
        services.AddScoped<AuditRunner>();
        services.AddScoped<ISeoGeoAuditService, SeoGeoAuditService>();
        services.AddSeoGeoAuditChecks();
        services.AddSingleton<AuditCheckRegistry>();
        services.AddSingleton<IAuditCheckRegistry>(sp => sp.GetRequiredService<AuditCheckRegistry>());
        services.Configure<SeoGeoAuditOptions>(o =>
        {
            o.Scope.ExcludePaths = ExcludedPaths;
            o.Engine.AuditTimeoutMinutes = TimeoutMinutes;
            OptionsSetup?.Invoke(o);
        });
        services.AddHttpClient("SeoGeoAudit", (sp, client) => client.BaseAddress = new Uri(Origin(sp) + "/1"));
        var psi = Substitute.For<IPageSpeedInsightsClient>();
        psi.GetAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                PsiCalls.Add(call.ArgAt<string>(1));
                return new PsiResult(1, 100, 0.05m, 1, 0.2m, false, null);
            });
        services.AddSingleton(psi);
        RegisterContent(services);
        ServicesSetup?.Invoke(services);
    }

    private void RegisterContent(IServiceCollection services)
    {
        var context = Substitute.For<IUmbracoContext>();
        var factory = Substitute.For<IUmbracoContextFactory>();
        factory.EnsureUmbracoContext().Returns(_ =>
            new UmbracoContextReference(context, false, Substitute.For<IUmbracoContextAccessor>()));
        var navigation = Substitute.For<IDocumentNavigationQueryService>();
        var nodes = new List<IPublishedContent>();
        for (int id = 1; id <= PageCount; id++)
        {
            var node = Substitute.For<IPublishedContent>();
            node.Id.Returns(id);
            node.Key.Returns(new Guid(id, 0, 0, new byte[8]));
            node.TemplateId.Returns(ServiceTree && id == 3 ? null : 1);
            node.Path.Returns(MultiSite && id == 3 ? "-1,3" : id == 1 ? "-1,1" : $"-1,1,{id}");
            node.ContentType.ItemType.Returns(PublishedItemType.Content);
            node.ContentType.Alias.Returns(MultiSite && id == 2 ? "hidden" : "landing");
            var culture = AlternateCulture && id == 3 ? "fr-FR" : "en-US";
            node.Cultures.Returns(new Dictionary<string, PublishedCultureInfo>
                { [culture] = new(culture, $"Page {id}", id.ToString(), DateTime.UnixEpoch) });
            node.IsPublished(culture).Returns(true);
            if (MultiSite)
            {
                node.Cultures.Returns(new Dictionary<string, PublishedCultureInfo>
                {
                    ["fr-FR"] = new("fr-FR", "French", "fr", DateTime.UnixEpoch),
                    ["en-US"] = new("en-US", "English", "en", DateTime.UnixEpoch)
                });
                node.IsPublished("fr-FR").Returns(id != 2);
            }

            nodes.Add(node);
        }
        var byKey = nodes.ToDictionary(n => n.Key);
        context.Content!.GetByIdAsync(Arg.Any<int>()).Returns(c => nodes.ElementAtOrDefault(c.Arg<int>() - 1));
        context.Content.GetByIdAsync(Arg.Any<Guid>()).Returns(c => byKey.GetValueOrDefault(c.Arg<Guid>()));
        navigation.TryGetRootKeys(out Arg.Any<IEnumerable<Guid>>()).Returns(call =>
        {
            OnCrawl?.Invoke();
            call[0] = nodes.Where(n => n.Id == 1 || MultiSite && n.Id == 3).Select(n => n.Key);
            return true;
        });
        var rootKey = nodes.FirstOrDefault()?.Key ?? Guid.Empty;
        navigation.TryGetChildrenKeys(rootKey, out Arg.Any<IEnumerable<Guid>>()).Returns(call =>
        {
            call[1] = nodes.Skip(1).Where(n => !MultiSite || n.Id != 3).Select(n => n.Key);
            return true;
        });
        var bindings = Substitute.For<IDomainService>();
        services.AddSingleton(bindings);
        if (PathBinding)
        {
            var domain = Substitute.For<global::Umbraco.Cms.Core.Models.IDomain>();
            domain.RootContentId.Returns(3);
            domain.DomainName.Returns("example.test/brand");
            bindings.GetAllAsync(false).Returns(new[] { domain }.AsEnumerable());
        }
        services.AddSingleton(factory).AddSingleton(navigation);
        services.AddSingleton<IPublishedUrlProvider>(sp =>
        {
            var urls = Substitute.For<IPublishedUrlProvider>();
            var origin = Origin(sp);
            urls.GetUrl(Arg.Any<IPublishedContent>(), UrlMode.Absolute, Arg.Any<string>(), Arg.Any<Uri>()).Returns(call =>
            {
                var id = call.Arg<IPublishedContent>().Id;
                var domain = (AlternateDomain || MultiSite && !SharedHost) && id == 3 ? "https://second.test" : origin;
                return $"{domain}/{(MultiSite && !SharedHost && id == 3 ? 1 : id)}";
            });
            return urls;
        });
        var router = Substitute.For<IPublishedRouter>();
        foreach (var node in nodes.Where(_ => ObserveRequest == null))
        {
            var builder = Substitute.For<IPublishedRequestBuilder>();
            var request = Substitute.For<IPublishedRequest>();
            request.PublishedContent.Returns(node);
            request.Culture.Returns("en-US");
            var path = "/" + node.Id;
            router.CreateRequestAsync(Arg.Is<Uri>(u => u.AbsolutePath == path)).Returns(builder);
            router.RouteRequestAsync(builder, Arg.Any<RouteRequestOptions>()).Returns(request);
        }
        services.AddSingleton(router);
        services.AddSingleton(Substitute.For<IContentService>());
        services.AddSingleton(Substitute.For<IMediaService>());
        services.AddSingleton(Substitute.For<ILanguageService>());
        services.AddSingleton(Substitute.For<ITemplateService>());
    }

    private void Configure(IApplicationBuilder app)
    {
        if (ObserveRequest != null) app.Use(ObserveRequest);
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseEndpoints(routes =>
        {
            routes.MapControllers();
            routes.MapGet("/", () => Results.Content("<!doctype html><body></body>", "text/html"));
            routes.MapMethods("/{id:int:min(1)}", ["GET", "HEAD"], async (int id, CancellationToken ct) =>
            {
                if (id > PageCount) return Results.NotFound();
                if (BeforePage != null) await BeforePage(id, ct);
                var title = HasTitle || id != 1 ? $"<title>Page {id}</title>" : "";
                var heading = HasHeading ? $"<h1>Page {id}</h1>" : "";
                return Results.Content($"<html lang='en'><head>{title}</head><body>{heading}<p>Page {id}</p></body></html>", "text/html");
            });
            routes.MapGet("/robots.txt", async (CancellationToken ct) =>
                Results.Text(File.Exists(Robots) ? await File.ReadAllTextAsync(Robots, ct) : "User-agent: *\nAllow: /\n"));
            routes.MapGet("/sitemap.xml", (HttpContext ctx) =>
            {
                var origin = Origin(ctx.RequestServices);
                var links = Enumerable.Range(1, PageCount).Select(i => $"<url><loc>{origin}/{i}</loc></url>");
                return Results.Text($"<urlset xmlns='http://www.sitemaps.org/schemas/sitemap/0.9'>{string.Concat(links)}</urlset>", "application/xml");
            });
        });
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "integration");
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(root.FullName)) root.Delete(true);
    }
}

internal sealed class Capture(System.Collections.Concurrent.ConcurrentBag<string> messages) : ILoggerProvider, ILogger
{
    public ILogger CreateLogger(string categoryName) => this;
    public void Dispose() { }
    public IDisposable? BeginScope<T>(T state) where T : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Log<T>(LogLevel level, EventId id, T state, Exception? ex, Func<T, Exception?, string> format)
        => messages.Add(format(state, ex) + ex);
}

internal sealed class TestAuth(Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions> options,
    ILoggerFactory logger, System.Text.Encodings.Web.UrlEncoder encoder)
    : Microsoft.AspNetCore.Authentication.AuthenticationHandler<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<Microsoft.AspNetCore.Authentication.AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Scheme.Name == Constants.Security.BackOfficeAuthenticationType
            ? "Bearer " + Request.Cookies["UMB_UCONTEXT"] : Request.Headers.Authorization.ToString();
        if (token is not ("Bearer integration" or "Bearer reader" or "Bearer editor" or "Bearer other" or "Bearer outside" or "Bearer settings" or "Bearer connector" or "Bearer analyst" or "Bearer member"))
            return Task.FromResult(Microsoft.AspNetCore.Authentication.AuthenticateResult.NoResult());
        var claims = new List<Claim>();
        if (token != "Bearer member") claims.Add(new("permission", SeoGeoAuditPermissions.Read));
        if (token != "Bearer outside") claims.Add(new("backoffice", "true"));
        if (token == "Bearer analyst")
        {
            claims.Add(new("permission", SeoGeoAuditPermissions.Integrations));
            claims.Add(new("permission", SeoGeoAuditPermissions.Settings));
        }
        if (token == "Bearer settings") claims.Add(new("permission", SeoGeoAuditPermissions.Settings));
        if (token == "Bearer connector") claims.Add(new("permission", SeoGeoAuditPermissions.Integrations));
        if (token == "Bearer integration") claims.Add(new(ClaimTypes.Role, "admin"));
        if (token != "Bearer member") claims.Add(new("SeoGeoAudit.Site", token == "Bearer other" ? "3" : "1"));
        if (token is "Bearer editor" or "Bearer other")
        {
            foreach (var permission in new[] { SeoGeoAuditPermissions.Run, SeoGeoAuditPermissions.Export })
                claims.Add(new("permission", permission));
            claims.Add(new("SeoGeoAudit.Document", "1"));
            claims.Add(new("SeoGeoAudit.Edit", "1"));
        }
        var ticket = new Microsoft.AspNetCore.Authentication.AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity(claims, "test")), "test");
        return Task.FromResult(Microsoft.AspNetCore.Authentication.AuthenticateResult.Success(ticket));
    }
}
