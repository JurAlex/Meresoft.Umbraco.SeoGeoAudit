using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Geo;

public sealed class AiVisibilityGscCheckTests() : AuditCheckTestBase(new AiVisibilityGscCheck())
{
    protected override AuditContext Passing() => Report(1);

    protected override AuditContext Failing() => Report(0);

    protected override AuditContext Error() => Report(null);

    private static AuditContext Report(long? impressions)
    {
        var options = new SeoGeoAuditOptions();
        options.Integrations.GoogleSearchConsole.Enabled = true;
        var client = Substitute.For<IGeoSearchReport>();
        client.GetGenerativeAiReportAsync("https://example.test", Arg.Any<CancellationToken>())
            .Returns(impressions is null
                ? Task.FromException<(long, long)?>(new HttpRequestException("Report request failed"))
                : Task.FromResult<(long, long)?>((0, impressions.Value)));
        var services = new ServiceCollection().AddSingleton(Options.Create(options)).AddSingleton(client);
        return Create(_ => Response(""), services);
    }
}
