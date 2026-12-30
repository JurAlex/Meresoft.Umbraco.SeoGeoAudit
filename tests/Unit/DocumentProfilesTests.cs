using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

/// <summary>Resolves the profile of a document type and rejects configuration that names unknown values.</summary>
public sealed class DocumentProfilesTests
{
    private static readonly string[] Editorial =
    [
        "content.author.present", "content.author.schema", "content.citations", "content.faq.block", "content.freshness",
        "content.published-date", "content.question-headings", "content.updated-date", "geo.quotes.data-backed", "geo.topic-depth"
    ];

    private static ProfileOptions Bind(params (string Key, string Value)[] values)
    {
        var options = new ProfileOptions();
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build().Bind(options);
        return options;
    }

    private static ValidateOptionsResult Validate(ProfileOptions options)
    {
        using var services = new ServiceCollection().AddSeoGeoAuditChecks()
            .AddScoped<IAuditCheckRegistry, AuditCheckRegistry>()
            .AddSingleton(Options.Create(new SeoGeoAuditOptions())).BuildServiceProvider(true);
        return new ProfileOptionsValidator(services.GetRequiredService<IServiceScopeFactory>()).Validate(null, options);
    }

    [Theory]
    [InlineData("default", false, false)]
    [InlineData("article", false, false)]
    [InlineData("product", true, false)]
    [InlineData("home", true, false)]
    [InlineData("listing", true, true)]
    [InlineData("contact", true, true)]
    public void BuiltInProfilesExcludeOnlyInapplicableChecks(string name, bool editorial, bool thin)
    {
        var profile = new ProfileSet(Bind(("DocumentTypes:landing", name.ToUpperInvariant()))).For("LANDING");
        Assert.Equal(name, profile.Name);
        string[] schema = name switch
        {
            "article" => ["schema.product"], "product" => ["schema.article"],
            "home" => ["schema.article", "schema.product"], _ => []
        };
        Assert.Equal((editorial ? Editorial : []).Concat(thin ? ["content.thin"] : []).Concat(schema).Order(StringComparer.Ordinal),
            profile.Exclude.Order(StringComparer.Ordinal));
        Assert.True(Validate(Bind(("DocumentTypes:landing", name))).Succeeded);
    }

    [Fact]
    public void UnmappedTypesKeepEveryCheck()
    {
        var profile = new ProfileSet(new ProfileOptions()).For("anything");
        Assert.Equal("default", profile.Name);
        Assert.Empty(profile.Exclude);
        var limits = new Dictionary<string, string> { ["MinContentWords"] = "300" };
        Assert.Same(limits, profile.Limits(limits));
    }

    [Fact]
    public void ConfigurationExtendsProfiles()
    {
        var set = new ProfileSet(Bind(("DocumentTypes:contactPage", "contact"), ("DocumentTypes:promo", "landing"),
            ("Definitions:contact:Thresholds:MinInternalLinks", "1"),
            ("Definitions:landing:Exclude:0", "content.faq.block"), ("Definitions:landing:Thresholds:mincontentwords", "150")));
        Assert.Contains("content.thin", set.For("contactPage").Exclude.ToArray());
        var defaults = AuditRunner.BuildThresholds(new SeoGeoAuditOptions());
        Assert.Equal("1", set.For("contactPage").Limits(defaults)["MinInternalLinks"]);
        Assert.Equal(["content.faq.block"], set.For("promo").Exclude);
        Assert.Equal("150", set.For("promo").Limits(defaults)["MinContentWords"]);
        Assert.Equal("50", set.For("promo").Limits(defaults)["TitleLengthMin"]);
    }

    [Fact]
    public void SavedMappingsWinAndUnknownOnesAreIgnored()
    {
        var options = Bind(("DocumentTypes:landing", "contact"), ("DocumentTypes:news", "article"));
        var set = new ProfileSet(options, new Dictionary<string, string> { ["Landing"] = "home", ["news"] = "removed" });
        Assert.Equal("home", set.For("landing").Name);
        Assert.Equal("article", set.For("news").Name);
    }

    [Theory]
    [InlineData("DocumentTypes:landing", "missing", "'missing'")]
    [InlineData("Definitions:landing:Exclude:0", "content.typo", "'content.typo'")]
    [InlineData("Definitions:landing:Exclude:0", "tech.robots.exists", "'tech.robots.exists'")]
    [InlineData("Definitions:landing:Severities:content.typo", "Info", "'content.typo'")]
    [InlineData("Definitions:landing:Severities:tech.robots.exists", "Info", "'tech.robots.exists'")]
    [InlineData("Definitions:landing:Severities:content.thin", "7", "content.thin")]
    [InlineData("Definitions:landing:Thresholds:Words", "5", "'Words'")]
    [InlineData("Definitions:landing:Thresholds:MinContentWords", "-1", "MinContentWords")]
    [InlineData("Definitions:landing:Thresholds:TitleLengthMin", "60", "TitleLengthMin")]
    [InlineData("Definitions:a-profile-name-that-is-longer-than-fifty-characters:Exclude:0", "content.thin", "a-profile-name")]
    public void InvalidValuesAreNamed(string key, string value, string expected)
    {
        var result = Validate(Bind((key, value)));
        Assert.True(result.Failed);
        Assert.Contains(expected, result.FailureMessage);
    }

    [Fact]
    public void FingerprintsCompareEffectiveMappingsAndThresholdsWithoutCredentials()
    {
        var options = new SeoGeoAuditOptions();
        string Capture(params (string Key, string Value)[] entries) => AuditConfiguration.Capture(
            [], new ProfileSet(Bind(entries)), AuditRunner.BuildThresholds(options), options);
        var original = Capture();
        Assert.Equal(original, Capture(("DocumentTypes:post", "default")));
        var mapped = Capture(("DocumentTypes:post", "contact"), ("DocumentTypes:news", "article"));
        Assert.NotEqual(original, mapped);
        options.Integrations.PageSpeedInsights.ApiKey = "ignored";
        Assert.Equal(mapped, Capture(("DocumentTypes:news", "article"), ("DocumentTypes:post", "contact")));
        options.Thresholds.TitleLengthMin++;
        Assert.NotEqual(original, Capture());
        var metrics = new AuditScoring(new AuditCheckRegistry([])).Finish() with { ConfigurationFingerprint = original };
        Assert.Null(AuditConfiguration.Warning(metrics, metrics));
        Assert.Equal("Different", AuditConfiguration.Warning(metrics, metrics with { ConfigurationFingerprint = mapped }));
        Assert.Equal("Unknown", AuditConfiguration.Warning(metrics, metrics with { Version = 100 }));
        Assert.Equal("Unknown", AuditConfiguration.Warning(null, metrics));
    }
}
