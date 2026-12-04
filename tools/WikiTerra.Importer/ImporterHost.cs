using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WikiTerra.Data;

namespace WikiTerra.Importer;

public static class ImporterHost
{
    public static ServiceProvider Build(ImporterOptions options)
    {
        var services = new ServiceCollection();

        services.AddLogging(builder => builder
            .AddSimpleConsole(console => console.SingleLine = true)
            .SetMinimumLevel(LogLevel.Information));

        services.AddWikiTerraData(options.ConnectionString);

        return services.BuildServiceProvider();
    }

    /// <summary>Locates the Web project's wwwroot/media, so the importer can fill the cache.</summary>
    public static string ResolveMediaDirectory(ImporterOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.MediaDirectory)) return options.MediaDirectory;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WikiTerra.slnx")))
            dir = dir.Parent;

        var root = dir?.FullName ?? Directory.GetCurrentDirectory();
        return Path.Combine(root, "src", "WikiTerra.Web", "wwwroot", "media");
    }
}
