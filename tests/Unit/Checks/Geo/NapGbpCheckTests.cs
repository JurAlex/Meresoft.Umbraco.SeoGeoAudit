using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Geo;

public sealed class NapGbpCheckTests() : AuditCheckTestBase(new NapGbpCheck())
{
    protected override AuditContext Passing() => Business("+12025550123");

    protected override AuditContext Failing() => Business("+12025550124");

    protected override AuditContext Error() => Business(null);

    private static AuditContext Business(string? phone)
    {
        const string html = """
            <script type="application/ld+json">
            {"@type":"LocalBusiness","name":"Acme","telephone":"+1 (202) 555-0123",
             "address":{"streetAddress":"42 Main St","addressLocality":"Boston"}}
            </script>
            """;
        var options = new SeoGeoAuditOptions();
        options.Integrations.GoogleBusinessProfile.Enabled = true;
        var client = Substitute.For<IGeoBusinessProfile>();
        client.GetProfileAsync("https://example.test", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, string, string)?>(("ACME", phone ?? "", "42 Main St, Boston")));
        var services = new ServiceCollection().AddSingleton(Options.Create(options)).AddSingleton(client);
        return Create(_ => phone is null ? throw new HttpRequestException("Page unavailable") : Response(html), services);
    }
}
