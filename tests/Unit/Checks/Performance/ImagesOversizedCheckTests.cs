using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Xunit;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class ImagesOversizedCheckTests() : AuditCheckTestBase(new ImagesOversizedCheck())
{
    protected override AuditContext Passing() => Image(200 * 1024);

    protected override AuditContext Failing() => Image(200 * 1024 + 1);

    [Fact]
    public async Task IgnoresTheSizeOfAnErrorPage() => Assert.Equal(AuditStatus.Passed,
        (await new ImagesOversizedCheck().ExecuteAsync(Image(900 * 1024, HttpStatusCode.NotFound), default)).Status);

    private static AuditContext Image(int bytes, HttpStatusCode status = HttpStatusCode.OK) => Create(request =>
    {
        if (request.Method == HttpMethod.Get)
            return Response("<img src='/photo.webp'>");
        if (request.Method != HttpMethod.Head || request.RequestUri?.AbsolutePath != "/photo.webp")
            throw new InvalidOperationException("Unexpected image request");
        var response = Response("", "image/webp", status);
        response.Content.Headers.ContentLength = bytes;
        return response;
    });
}
