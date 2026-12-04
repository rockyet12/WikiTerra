using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace WikiTerra.Data;

/// <summary>
/// Used only by <c>dotnet ef</c>. Without it, the CLI would have to boot the startup project
/// (the importer), which executes an import on launch.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<WikiTerraDbContext>
{
    public const string DefaultConnectionString =
        "Server=localhost;Port=3306;Database=wiki_terra;User Id=root;Password=root;AllowUserVariables=true;";

    public WikiTerraDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("WIKITERRA_CONNECTION") is { Length: > 0 } cs
                ? cs
                : DefaultConnectionString;

        var options = new DbContextOptionsBuilder<WikiTerraDbContext>()
            .UseMySql(connectionString, new MySqlServerVersion(new Version(10, 11, 0)))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new WikiTerraDbContext(options);
    }
}
