using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using WikiTerra.Core.Abstractions;
using WikiTerra.Data;

namespace WikiTerra.Tests.Integration;

/// <summary>
/// Shared probe for every integration test. Integration tests are discovered but skipped
/// (not failed) while the environment is not ready, so `dotnet test` stays green on a
/// machine without MariaDB and turns live automatically once the backend + import are done.
/// </summary>
public static class IntegrationEnvironment
{
    public const string DefaultConnectionString =
        "Server=localhost;Port=3306;Database=wiki_terra;User Id=root;Password=root;AllowUserVariables=true;";

    /// <summary>Override: WIKITERRA_TEST_DB="Server=...;Database=wiki_terra;User Id=...;Password=...;"</summary>
    public static string ConnectionString =>
        Environment.GetEnvironmentVariable("WIKITERRA_TEST_DB") is { Length: > 0 } cs ? cs : DefaultConnectionString;

    public const string MediaDirectoryEnvVar = "WIKITERRA_MEDIA_DIR";

    public static readonly string[] RequiredTables =
    [
        "bosses", "boss_sections", "boss_tips", "boss_trivia", "boss_drops",
        "items", "enemies", "search_entries", "progress_boards", "progress_entries"
    ];

    private static readonly Lazy<(string? SkipReason, string Detail)> Probe = new(ProbeCore);

    /// <summary>Null when integration tests can run; otherwise the reason they are skipped.</summary>
    public static string? SkipReason => Probe.Value.SkipReason;

    /// <summary>Human readable diagnosis, used by verify.sh and bug reports.</summary>
    public static string Detail => Probe.Value.Detail;

    public static string MediaDirectory =>
        Environment.GetEnvironmentVariable(MediaDirectoryEnvVar) is { Length: > 0 } dir
            ? dir
            : Path.Combine(RepoRoot(), "src", "WikiTerra.Web", "wwwroot", "media");

    private static (string? SkipReason, string Detail) ProbeCore()
    {
        string? dbError;
        if (!TableExists("bosses", out dbError)) return ("integration: MariaDB/wiki_terra no disponible", dbError!);

        var missing = RequiredTables.Where(t => !TableExists(t, out _)).ToList();
        if (missing.Count > 0)
            return ("integration: faltan tablas", $"tablas ausentes en wiki_terra: {string.Join(", ", missing)}");

        var register = DiRegistration.Find(out var diError);
        if (register is null) return ("integration: backend (DI) no implementado", diError!);

        var services = new ServiceCollection();
        try
        {
            register(services, ConnectionString);
        }
        catch (Exception ex)
        {
            return ("integration: AddWikiTerraData lanzó una excepción", ex.ToString());
        }

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var unresolved = new (Type Type, string Name)[]
            {
                (typeof(IBossRepository), nameof(IBossRepository)),
                (typeof(IItemRepository), nameof(IItemRepository)),
                (typeof(IEnemyRepository), nameof(IEnemyRepository)),
                (typeof(ISearchService), nameof(ISearchService)),
                (typeof(IProgressService), nameof(IProgressService))
            }
            .Where(s => scope.ServiceProvider.GetService(s.Type) is null)
            .Select(s => s.Name)
            .ToList();

        if (unresolved.Count > 0)
            return ("integration: servicios no registrados",
                $"AddWikiTerraData no resuelve: {string.Join(", ", unresolved)}");

        return (null, "DB ok; DI ok");
    }

    public static bool TableExists(string table, out string? error)
    {
        try
        {
            using var connection = new MySqlConnection(ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = @t";
            command.Parameters.AddWithValue("@t", table);
            var exists = Convert.ToInt64(command.ExecuteScalar()) > 0;
            error = exists ? null : $"la tabla '{table}' no existe en wiki_terra";
            return exists;
        }
        catch (Exception ex)
        {
            error = $"no se pudo conectar a MariaDB: {ex.Message}";
            return false;
        }
    }

    public static long Scalar(string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = new MySqlConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        var result = command.ExecuteScalar();
        return result is null or DBNull ? -1 : Convert.ToInt64(result);
    }

    public static double? ScalarDouble(string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = new MySqlConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        var result = command.ExecuteScalar();
        return result is null or DBNull ? null : Convert.ToDouble(result);
    }

    /// <summary>Builds the service provider the Web app would use; null + reason when unready.</summary>
    public static ServiceProvider? TryCreateProvider(out string reason)
    {
        reason = SkipReason ?? "";
        if (SkipReason is not null) return null;
        var register = DiRegistration.Find(out var error);
        if (register is null)
        {
            reason = error ?? "AddWikiTerraData no encontrado";
            return null;
        }

        var services = new ServiceCollection();
        services.AddLogging();
        register(services, ConnectionString);
        return services.BuildServiceProvider();
    }

    public static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WikiTerra.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repo (WikiTerra.slnx)");
    }

    /// <summary>
    /// Reflection shim so the integration tests compile and stay green before WikiTerra.Data
    /// ships <c>AddWikiTerraData(IServiceCollection, string)</c>. Once it exists, this finds it.
    /// </summary>
    private static class DiRegistration
    {
        private static readonly Lazy<Action<IServiceCollection, string>?> Cached = new(Find);

        public static Action<IServiceCollection, string>? Find(out string? error)
        {
            error = Error;
            return Cached.Value;
        }

        private static string? Error { get; set; }

        private static Action<IServiceCollection, string>? Find()
        {
            var assembly = typeof(WikiTerraDbContext).Assembly;
            var method = assembly.GetTypes()
                .Where(t => t.IsAbstract && t.IsSealed)
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .FirstOrDefault(m =>
                {
                    var parameters = m.GetParameters();
                    return m.Name.Contains("AddWikiTerra", StringComparison.Ordinal)
                        && parameters.Length >= 1
                        && parameters[0].ParameterType == typeof(IServiceCollection);
                });

            if (method is null)
            {
                Error = $"WikiTerra.Data no expone AddWikiTerraData(IServiceCollection, ...): " +
                        $"tipos públicos = {string.Join(", ", assembly.GetExportedTypes().Select(t => t.Name))}";
                return null;
            }

            var parameters = method.GetParameters();
            return (services, connectionString) =>
            {
                var args = new object?[parameters.Length];
                args[0] = services;
                for (var i = 1; i < parameters.Length; i++)
                {
                    var p = parameters[i];
                    args[i] = p.ParameterType == typeof(string)
                        ? connectionString
                        : p.HasDefaultValue ? p.DefaultValue : Activator.CreateInstance(p.ParameterType);
                }

                method.Invoke(null, args);
            };
        }
    }
}

/// <summary>A [Fact] that skips itself while the integration environment is not ready.</summary>
public sealed class IntegrationFactAttribute : FactAttribute
{
    public IntegrationFactAttribute()
    {
        if (IntegrationEnvironment.SkipReason is { } reason) Skip = reason;
    }
}

/// <summary>A [Theory] that skips itself while the integration environment is not ready.</summary>
public sealed class IntegrationTheoryAttribute : TheoryAttribute
{
    public IntegrationTheoryAttribute()
    {
        if (IntegrationEnvironment.SkipReason is { } reason) Skip = reason;
    }
}
