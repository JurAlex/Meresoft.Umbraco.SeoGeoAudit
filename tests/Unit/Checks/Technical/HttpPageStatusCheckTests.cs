using System.Net;
using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Xunit;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class HttpPageStatusCheckTests() : AuditCheckTestBase(new HttpPageStatusCheck())
{
    protected override AuditContext Passing() => WithHtml("<p>Page</p>");

    protected override AuditContext Failing() => WithHttpResponse(HttpStatusCode.NotFound, "");

    [Theory]
    [InlineData("/end=200", AuditStatus.Passed, null)]
    [InlineData("/end=500", AuditStatus.Failed, "HTTP 500 after redirects: https://example.test/page → https://example.test/end")]
    [InlineData("/page=0", AuditStatus.Failed, "redirect loop: https://example.test/page → https://example.test/page")]
    [InlineData("http://example.test/page=200", AuditStatus.Failed, "from HTTPS to HTTP: https://example.test/page → http://example.test/page")]
    [InlineData("/end=429", AuditStatus.Skipped, "429")]
    public async Task FollowsRedirects(string target, AuditStatus expected, string? message)
    {
        var parts = target.Split('=');
        var result = await new HttpPageStatusCheck().ExecuteAsync(Create(request =>
        {
            if (request.RequestUri!.AbsoluteUri != PageUrl) return Response("", status: (HttpStatusCode)int.Parse(parts[1]));
            var response = Response("", status: HttpStatusCode.Found);
            response.Headers.Location = new Uri(parts[0], UriKind.RelativeOrAbsolute);
            return response;
        }), default);
        result.Status.Should().Be(expected, result.Message);
        if (message != null) result.Message.Should().Contain(message);
    }
}
