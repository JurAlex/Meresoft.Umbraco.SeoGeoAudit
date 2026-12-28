using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Xunit;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class HttpRedirectChainCheckTests() : AuditCheckTestBase(new HttpRedirectChainCheck()), IAsyncLifetime
{
    protected override AuditContext Passing() => At("/one");

    protected override AuditContext Failing() => At("/two");

    // Use a non-redirecting client only against this isolated fixture.
    private readonly WebApplication server = WebApplication.CreateSlimBuilder().Build();

    public async Task InitializeAsync()
    {
        server.MapMethods("/two", ["HEAD"], () => Results.Redirect("/one"));
        server.MapMethods("/one", ["HEAD"], () => Results.Redirect("/end"));
        server.MapMethods("/end", ["HEAD"], () => Results.Ok());
        server.MapMethods("/abort", ["HEAD"], (HttpContext context) => context.Abort());
        server.Urls.Add("http://127.0.0.1:0");
        await server.StartAsync();
    }

    protected override AuditContext Error() => At("/abort");

    private AuditContext At(string path)
    {
        var ctx = Create(_ => Response(""), url: server.Urls.Single() + path);
        return new AuditContext
        {
            Url = ctx.Url, SiteDomain = ctx.SiteDomain, Culture = ctx.Culture, Services = ctx.Services,
            Thresholds = ctx.Thresholds, Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        };
    }

    public async Task DisposeAsync() => await server.DisposeAsync();
}
