using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Data.SqlClient;
using OpenIddict.Server.AspNetCore;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core;

var origin = new Uri(Environment.GetEnvironmentVariable("SEOGEO_TEST_URL") ?? "http://127.0.0.1:51873");
if (origin.Host != "127.0.0.1" || origin.Scheme != "http" || origin.PathAndQuery != "/")
    throw new InvalidOperationException("The fixture requires an isolated IPv4 loopback origin.");
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
var ct = timeout.Token;
await using var database = new Database();
Database.Require("SEOGEO_TEST_EDITOR");
Database.Require("SEOGEO_TEST_ADMIN");
Database.Require("SEOGEO_TEST_PASSWORD");
var owned = Environment.GetEnvironmentVariable("SEOGEO_TEST_CATALOG");
if (owned is null) await database.CreateAsync(ct);
else if (!System.Text.RegularExpressions.Regex.IsMatch(owned, @"^SeoGeoTest_[0-9a-f]{32}$"))
    throw new InvalidOperationException("Invalid fixture catalog.");
var connection = new SqlConnectionStringBuilder(database.Connection);
if (owned != null) connection.InitialCatalog = owned;
Console.WriteLine("SEOGEO_CATALOG=" + connection.InitialCatalog);
var home = Environment.GetEnvironmentVariable("SEOGEO_TEST_HOME") ?? Directory.CreateTempSubdirectory("SeoGeoHost_").FullName;
Directory.CreateDirectory(Path.Combine(home, "wwwroot"));
Directory.CreateDirectory(Path.Combine(home, "Views"));
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    ContentRootPath = home, EnvironmentName = "Development"
});
builder.WebHost.UseUrls(origin.GetLeftPart(UriPartial.Authority)).UseStaticWebAssets();
builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), false)
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:umbracoDbDSN"] = connection.ConnectionString,
        ["ConnectionStrings:umbracoDbDSN_ProviderName"] = "Microsoft.Data.SqlClient",
        ["Umbraco:CMS:Unattended:UnattendedUserEmail"] = Database.Require("SEOGEO_TEST_ADMIN"),
        ["Umbraco:CMS:Unattended:UnattendedUserPassword"] = Database.Require("SEOGEO_TEST_PASSWORD"),
        ["Umbraco:CMS:WebRouting:UmbracoApplicationUrl"] = origin.ToString()
    });
var cms = builder.CreateUmbracoBuilder().AddBackOffice().AddWebsite();
if (Environment.GetEnvironmentVariable("SEOGEO_TEST_UPGRADE") == "1")
    cms.AddNotificationAsyncHandler<UmbracoApplicationStartingNotification, PreviousSchema>();
cms.AddComposers().Build();
builder.Services.Configure<OpenIddictServerAspNetCoreOptions>(o => o.DisableTransportSecurityRequirement = true);
builder.Services.AddHttpClient("SeoGeoAudit").ConfigurePrimaryHttpMessageHandler(() => new FixtureTransport(origin));
await using var app = builder.Build();
await app.BootUmbracoAsync();
app.UseUmbraco().WithMiddleware(u => { u.UseBackOffice(); u.UseWebsite(); })
    .WithEndpoints(u => { u.UseBackOfficeEndpoints(); u.UseWebsiteEndpoints(); });
app.MapGet("/robots.txt", () => Results.Text($"User-agent: *\nAllow: /\nSitemap: {origin}sitemap.xml\n"));
app.MapGet("/sitemap.xml", () =>
{
    string[] paths = ["alpha-en/", "alpha-en/about/", "alpha-fr/", "alpha-fr/about-francais/", "beta-en/", "beta-fr/"];
    var urls = string.Concat(paths.Select(path => $"<url><loc>{new Uri(origin, path)}</loc></url>"));
    return Results.Text($"<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">{urls}</urlset>", "application/xml");
});
var ready = false;
app.MapGet("/__fixture/ready", () => Volatile.Read(ref ready) ? Results.Ok() : Results.StatusCode(503));
await app.StartAsync(ct);
await using (var scope = app.Services.CreateAsyncScope())
{
    var sp = scope.ServiceProvider;
    if (sp.GetRequiredService<IRuntimeState>().Level != RuntimeLevel.Run ||
        sp.GetRequiredService<IAuditCheckRegistry>().GetAll().Count != 107)
        throw new InvalidOperationException("Umbraco or the audit Composer did not initialize.");
    await Seed.InstallAsync(sp, origin, ct);
}
Volatile.Write(ref ready, true);
Console.WriteLine("SEOGEO_READY");
if (Environment.GetEnvironmentVariable("SEOGEO_REAL_CHILD") == "1")
{
    await Console.In.ReadLineAsync(app.Lifetime.ApplicationStopping);
    app.Lifetime.StopApplication();
}
await app.WaitForShutdownAsync();

internal sealed class FixtureTransport(Uri origin) : DelegatingHandler(new HttpClientHandler
    { AllowAutoRedirect = false, UseProxy = false, UseCookies = false })
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
        request.RequestUri?.GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority)
            ? base.SendAsync(request, ct) : throw new HttpRequestException("Outside the isolated Umbraco fixture.");
}
