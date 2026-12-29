using System.Net;
using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Xunit;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class CanonicalTargetCheckTests() : AuditCheckTestBase(new CanonicalTargetCheck())
{
    private const string Other = "<link rel=canonical href='/other'>";

    protected override AuditContext Passing() => WithOtherPage(Other, "<p>Fine</p>");

    protected override AuditContext Failing() => WithOtherPage(Other, "", HttpStatusCode.NotFound);

    [Theory]
    [InlineData("<link rel=canonical href='/page#top'>", AuditStatus.Passed)]
    [InlineData("<meta name=robots content=noindex><link rel=canonical href='/page'>", AuditStatus.Passed)]
    [InlineData("", AuditStatus.NotApplicable)]
    [InlineData("<link rel=canonical href=''>", AuditStatus.NotApplicable)]
    [InlineData("<link rel=canonical href='/a'><link rel=canonical href='/b'>", AuditStatus.NotApplicable)]
    [InlineData("<link rel=canonical href='https://other.test/'>", AuditStatus.NotApplicable)]
    public async Task SendsNoRequestWhenThereIsNothingToOpen(string html, AuditStatus expected)
    {
        var result = await new CanonicalTargetCheck().ExecuteAsync(Create(request =>
            request.RequestUri!.AbsoluteUri == PageUrl ? Response(html) : throw new InvalidOperationException("Unexpected request")), default);
        result.Status.Should().Be(expected, result.Message);
    }

    [Theory]
    [InlineData(200, "<meta name=robots content=noindex>", AuditStatus.Failed, "noindex")]
    [InlineData(301, "", AuditStatus.Failed, "redirects to https://example.test/new")]
    [InlineData(500, "", AuditStatus.Failed, "HTTP 500")]
    [InlineData(429, "", AuditStatus.Skipped, "did not answer")]
    [InlineData(0, "", AuditStatus.Skipped, "did not answer")]
    public async Task ReportsAnUnusableTarget(int status, string body, AuditStatus expected, string message)
    {
        var result = await new CanonicalTargetCheck().ExecuteAsync(Create(request =>
        {
            if (request.RequestUri!.AbsoluteUri == PageUrl) return Response(Other);
            if (status == 0) throw new HttpRequestException("No answer");
            var response = Response(body, status: (HttpStatusCode)status);
            if (status == 301) response.Headers.Location = new Uri("/new", UriKind.Relative);
            return response;
        }), default);
        result.Status.Should().Be(expected, result.Message);
        result.Message.Should().Contain(message);
    }
}
