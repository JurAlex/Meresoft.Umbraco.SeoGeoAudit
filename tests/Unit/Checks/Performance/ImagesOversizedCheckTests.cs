using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class ImagesOversizedCheckTests() : AuditCheckTestBase(new ImagesOversizedCheck())
{
    protected override AuditContext Passing() => Image(200 * 1024);

    protected override AuditContext Failing() => Image(200 * 1024 + 1);

    private static AuditContext Image(int bytes) => Create(request =>
    {
        if (request.Method == HttpMethod.Get)
            return Response("<img src='/photo.webp'>");
        if (request.Method != HttpMethod.Head || request.RequestUri?.AbsolutePath != "/photo.webp")
            throw new InvalidOperationException("Unexpected image request");
        var response = Response("", "image/webp");
        response.Content.Headers.ContentLength = bytes;
        return response;
    });
}
