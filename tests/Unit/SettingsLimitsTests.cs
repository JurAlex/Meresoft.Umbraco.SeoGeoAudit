using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

/// <summary>Bounds that keep a wrong setting from overloading the site or hiding it from audits.</summary>
public sealed class SettingsLimitsTests
{
    private static readonly SeoGeoAuditOptionsValidator Validator = new();

    private static SeoGeoAuditOptions With(string path, int value)
    {
        object target = new SeoGeoAuditOptions();
        var root = (SeoGeoAuditOptions)target;
        var parts = path.Split('.');
        foreach (var part in parts[..^1]) target = target.GetType().GetProperty(part)!.GetValue(target)!;
        target.GetType().GetProperty(parts[^1])!.SetValue(target, value);
        // Keep each length pair ordered, so only the bound under test can fail.
        if (path == "Thresholds.TitleLengthMax" && value < 50) root.Thresholds.TitleLengthMin = 0;
        if (path == "Thresholds.TitleLengthMin") root.Thresholds.TitleLengthMax = 1000;
        if (path == "Thresholds.DescriptionLengthMax" && value < 120) root.Thresholds.DescriptionLengthMin = 0;
        if (path == "Thresholds.DescriptionLengthMin") root.Thresholds.DescriptionLengthMax = 5000;
        return root;
    }

    [Theory]
    [InlineData("Engine.MaxPagesPerRun", 1, 100_000)]
    [InlineData("Integrations.PageSpeedInsights.MaxPagesPerRun", 1, 10_000)]
    [InlineData("Integrations.PageSpeedInsights.CacheHours", 0, 720)]
    [InlineData("Thresholds.TitleLengthMin", 0, 999)]
    [InlineData("Thresholds.TitleLengthMax", 1, 1_000)]
    [InlineData("Thresholds.DescriptionLengthMin", 0, 4_999)]
    [InlineData("Thresholds.DescriptionLengthMax", 1, 5_000)]
    [InlineData("Thresholds.MinContentWords", 50, 10_000)]
    [InlineData("Thresholds.MinInternalLinks", 0, 1_000)]
    [InlineData("Thresholds.MaxImageSizeKb", 1, 102_400)]
    [InlineData("Thresholds.MaxDomSize", 1, 100_000)]
    public void ValuesOutsideTheBoundsAreRejectedByName(string path, int min, int max)
    {
        Assert.True(Validator.Validate(null, With(path, min)).Succeeded);
        Assert.True(Validator.Validate(null, With(path, max)).Succeeded);
        foreach (var value in new[] { min - 1, max + 1 })
            Assert.Contains(Validator.Validate(null, With(path, value)).Failures!, f => f.StartsWith(path, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("/")]
    [InlineData("//")]
    [InlineData("api")]
    [InlineData("https://example.test/api")]
    [InlineData("/search?q=1")]
    [InlineData(null)]
    public void PathThatWouldExcludeEverythingOrNothingIsRejected(string? path)
    {
        var options = new SeoGeoAuditOptions();
        options.Scope.ExcludePaths = ["/umbraco", path!];
        Assert.Contains(Validator.Validate(null, options).Failures!, f => f.StartsWith("Scope.ExcludePaths", StringComparison.Ordinal));
    }

    [Fact]
    public void DefaultsAndAnEmptyListAreValid()
    {
        Assert.True(Validator.Validate(null, new SeoGeoAuditOptions()).Succeeded);
        var options = new SeoGeoAuditOptions();
        options.Scope.ExcludePaths = [];
        Assert.True(Validator.Validate(null, options).Succeeded);
    }

    [Fact]
    public void SettingsSavedBeforeTheBoundsAreCorrectedAndNamed()
    {
        var saved = JsonSerializer.Deserialize<SeoGeoAuditOptions>("""
            {"Engine":{"MaxPagesPerRun":2000000},"Scope":{"ExcludePaths":["","/","api","/private"]},
             "Thresholds":{"TitleLengthMin":3000,"TitleLengthMax":4000,"MinInternalLinks":-1},
             "Integrations":{"AiVisibility":{"Enabled":true,"Providers":["OpenAI"]},"PageSpeedInsights":{"ApiKey":"kept"}}}
            """)!;
        var changed = SeoGeoAuditOptionsValidator.Correct(saved);
        Assert.True(Validator.Validate(null, saved).Succeeded);
        Assert.Equal(100_000, saved.Engine.MaxPagesPerRun);
        Assert.Equal(["/private"], saved.Scope.ExcludePaths);
        Assert.Equal((50, 60), (saved.Thresholds.TitleLengthMin, saved.Thresholds.TitleLengthMax));
        Assert.Equal(0, saved.Thresholds.MinInternalLinks);
        Assert.Equal("kept", saved.Integrations.PageSpeedInsights.ApiKey);
        Assert.Contains("Engine.MaxPagesPerRun", changed);
        Assert.Contains("Scope.ExcludePaths", changed);
        Assert.Empty(SeoGeoAuditOptionsValidator.Correct(new SeoGeoAuditOptions()));
    }
}
