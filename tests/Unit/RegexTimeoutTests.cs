using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

/// <summary>Cancellation cannot interrupt a regular expression, so every pattern over site content needs its own limit.</summary>
public sealed class RegexTimeoutTests
{
    public static TheoryData<string> Hostile() => new()
    {
        "# Guide\n" + new string('[', 1_000_000),
        "# a" + new string(' ', 1_000_000) + "b"
    };

    [Theory, MemberData(nameof(Hostile), DisableDiscoveryEnumeration = true)]
    public async Task HostileLlmsTxtEndsWithErrorInsteadOfHanging(string text)
    {
        var ctx = AuditContextBuilder.WithHtml(text);
        var result = await Task.Run(() => new LlmsTxtValidCheck().ExecuteAsync(ctx, default)).WaitAsync(TimeSpan.FromSeconds(20));
        result.Status.Should().Be(AuditStatus.Error);
        result.Message.Should().Be(nameof(RegexMatchTimeoutException));
    }

    [Fact]
    public async Task CheckDeadlineStopsManySlowLines()
    {
        // Each line stays below the limit of a single search, together they would take far longer than the deadline.
        var line = new string('[', 100_000) + "\n";
        var ctx = AuditContextBuilder.WithHtml("# Guide\n" + string.Concat(Enumerable.Repeat(line, 80)));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Task.Run(() => new LlmsTxtValidCheck().ExecuteAsync(ctx, deadline.Token)).WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void ChecksUseOnlyRegularExpressionsWithTimeout()
    {
        var folder = Path.Combine(Path.GetDirectoryName(Source())!, "../../src/Meresoft.Umbraco.SeoGeoAudit/Checks");
        var files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories);
        files.Should().NotBeEmpty();
        files.Where(f => Path.GetFileName(f) != "SafeRegex.cs")
            .SelectMany(f => File.ReadLines(f).Where(line => Regex.IsMatch(line, @"(?<!\w)(Regex\.\w+\(|new Regex\(|GeneratedRegex)"))
                .Select(line => $"{Path.GetFileName(f)}: {line.Trim()}"))
            .Should().BeEmpty("SafeRegex applies the timeout");

        static string Source([CallerFilePath] string path = "") => path;
    }
}
