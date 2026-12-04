using Microsoft.Extensions.DependencyInjection;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Dtos;
using WikiTerra.Data;
using WikiTerra.Data.Repositories;
using WikiTerra.Data.Services;

namespace WikiTerra.Tests.Unit;

/// <summary>
/// <c>AddWikiTerraData</c> is the seam between Data and Web: the Web resolves every service by
/// interface and the integration suite locates this method by reflection. These tests pin the
/// registration down without needing a live MariaDB (resolution only, no connection opened).
/// </summary>
public sealed class DependencyInjectionTests
{
    private const string ConnectionString =
        "Server=localhost;Port=3306;Database=wiki_terra;User Id=root;Password=root;";

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWikiTerraData(ConnectionString);
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData(typeof(IBossRepository), typeof(BossRepository))]
    [InlineData(typeof(IItemRepository), typeof(ItemRepository))]
    [InlineData(typeof(IEnemyRepository), typeof(EnemyRepository))]
    [InlineData(typeof(ISearchService), typeof(SearchService))]
    [InlineData(typeof(IProgressService), typeof(ProgressService))]
    public void AddWikiTerraData_RegistersTheServiceBehindItsInterface(Type contract, Type implementation)
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        var resolved = scope.ServiceProvider.GetRequiredService(contract);

        Assert.IsType(implementation, resolved);
    }

    [Fact]
    public void AddWikiTerraData_RegistersTheWikiDataSourceAsAnHttpClient()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        var source = scope.ServiceProvider.GetService<IWikiDataSource>();

        Assert.NotNull(source);
    }

    [Fact]
    public void AddWikiTerraData_KeepsTheRepositoriesScoped()
    {
        // Two scopes must not share an instance: no repository may be a singleton (the
        // DbContextFactory is disposed with its scope).
        using var provider = BuildProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<IBossRepository>(),
            second.ServiceProvider.GetRequiredService<IBossRepository>());
    }

    [Fact]
    public void AddWikiTerraData_ResolvesTheSameInstanceTwiceWithinAScope()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.Same(
            scope.ServiceProvider.GetRequiredService<ISearchService>(),
            scope.ServiceProvider.GetRequiredService<ISearchService>());
    }

    [Fact]
    public void AddWikiTerraData_ExposesTheImporterReportDtoContract()
    {
        // The importer returns this DTO; keeping it resolvable-by-shape catches a signature drift.
        var report = new ImportReportDto(25, 5001, 301, 5002, 100, []);

        Assert.Equal(25, report.Bosses);
        Assert.Empty(report.Warnings);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddWikiTerraData_BlankConnectionString_Throws(string? connectionString)
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() => services.AddWikiTerraData(connectionString!));
    }
}
