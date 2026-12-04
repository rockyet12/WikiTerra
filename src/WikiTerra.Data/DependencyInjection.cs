using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WikiTerra.Core.Abstractions;
using WikiTerra.Data.Repositories;
using WikiTerra.Data.Services;
using WikiTerra.Data.Wiki;

namespace WikiTerra.Data;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the EF Core context factory, every repository/service the Web layer resolves
    /// by interface, and the wiki HTTP source used by the importer.
    /// </summary>
    public static IServiceCollection AddWikiTerraData(this IServiceCollection services, string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("La cadena de conexión de WikiTerra es obligatoria.", nameof(connectionString));

        // Pomelo 9 does not know MariaDB 13.x, but the 10.11 dialect is fully compatible.
        var serverVersion = new MySqlServerVersion(new Version(10, 11, 0));

        services.AddDbContextFactory<WikiTerraDbContext>(options =>
            options
                .UseMySql(connectionString, serverVersion, mySql => mySql.EnableRetryOnFailure(2))
                .UseSnakeCaseNamingConvention());

        services.AddScoped<IBossRepository, BossRepository>();
        services.AddScoped<IItemRepository, ItemRepository>();
        services.AddScoped<IEnemyRepository, EnemyRepository>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<IProgressService, ProgressService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IAchievementService, AchievementService>();

        services.AddHttpClient<IWikiDataSource, WikiHttpDataSource>(client =>
        {
            client.BaseAddress = new Uri(WikiHttpDataSource.BaseUri);
            client.Timeout = TimeSpan.FromSeconds(60);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "WikiTerraImporter/1.0 (fan wiki project; local use)");
        });

        return services;
    }
}
