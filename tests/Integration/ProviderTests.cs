using Meresoft.Umbraco.SeoGeoAudit.Backoffice;
using Meresoft.Umbraco.SeoGeoAudit.Composer;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.DependencyInjection;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class ProviderTests
{
    [Theory]
    [InlineData("Microsoft.Data.SqlClient", true, true)]
    [InlineData(null, true, true)]
    [InlineData("Microsoft.Data.Sqlite", true, false)]
    [InlineData("Other", true, false)]
    [InlineData("Microsoft.Data.SqlClient", false, false)]
    public void OnlyConfiguredSqlServerRegistersThePlugin(string? provider, bool installed, bool enabled)
    {
        var builder = Substitute.For<IUmbracoBuilder>();
        var config = new ConfigurationManager();
        if (installed) config["ConnectionStrings:umbracoDbDSN"] = "Server=localhost;Database=Fixture";
        if (provider != null) config["ConnectionStrings:umbracoDbDSN_ProviderName"] = provider;
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        builder.Services.Returns(services);
        builder.Config.Returns(config);
        builder.BuilderLoggerFactory.Returns(NullLoggerFactory.Instance);
        new SeoGeoAuditComposer().Compose(builder);
        new SectionEntryPoint().Compose(builder);
        Assert.Equal(enabled, services.Any(s => s.ServiceType == typeof(AuditDbContext)));
        Assert.Equal(enabled, services.Any(s => s.ServiceType == typeof(AuditScheduler)));
        Assert.Equal(enabled, services.Any(s => s.ImplementationType == typeof(AuditManifestReader)));
        Assert.Equal(enabled, services.Any(s => s.ImplementationType == typeof(AuditMigrationHandler)));
        Assert.Contains(services, s => s.ServiceType == typeof(TimeProvider));
    }
}
