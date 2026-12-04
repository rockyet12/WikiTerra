using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WikiTerra.Importer;

var options = ImporterOptions.Parse(args);
if (options.ShowHelp)
{
    Console.WriteLine(ImporterOptions.HelpText);
    return 0;
}

using var provider = ImporterHost.Build(options);
var logger = provider.GetRequiredService<ILogger<Program>>();

try
{
    var importer = ActivatorUtilities.CreateInstance<WikiImporter>(provider);

    if (options.TranslateOnly)
    {
        await importer.TranslateOnlyAsync(options.TranslateLimit ?? int.MaxValue, CancellationToken.None);
        return 0;
    }

    var report = await importer.RunAsync(options, CancellationToken.None);
    return report is null ? 1 : 0;
}
catch (Exception ex)
{
    logger.LogError(ex, "La importación falló");
    return 1;
}
