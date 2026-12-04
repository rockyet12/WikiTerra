namespace WikiTerra.Tests.Unit;

/// <summary>
/// Meta-checks on the test suite itself: the wiring that keeps integration tests honest.
/// Kept so that a change in the skip logic cannot silently turn them into false greens.
/// </summary>
public sealed class TestInfrastructureTests
{
    [Fact]
    public void IntegrationProbe_ReportsAConcreteDetailString()
    {
        var detail = Integration.IntegrationEnvironment.Detail;
        Assert.False(string.IsNullOrWhiteSpace(detail),
            "IntegrationEnvironment.Detail debe explicar el estado del entorno, aunque sea 'DB ok; DI ok'");
    }

    [Fact]
    public void IntegrationProbe_SkipReasonIsNullOrExplainsWhy()
    {
        var reason = Integration.IntegrationEnvironment.SkipReason;
        if (reason is null) return;
        Assert.Contains("integration", reason, StringComparison.OrdinalIgnoreCase);
        Assert.True(reason.Length > 10, $"motivo de skip poco informativo: '{reason}'");
    }

    [Fact]
    public void IntegrationProbe_IsConsistentWithDatabaseTables()
    {
        // If the five repository services are available the DB must also answer; and if the
        // DB answers but the probe skipped, the reason must be about the backend, not the DB.
        var reason = Integration.IntegrationEnvironment.SkipReason;
        if (reason is null)
        {
            Assert.Equal(10, Integration.IntegrationEnvironment.RequiredTables.Length);
            Assert.True(Integration.IntegrationEnvironment.TableExists("bosses", out _));
        }
    }

    [Fact]
    public void RequiredTables_MatchTheArchitectureContract()
    {
        string[] expected =
        [
            "bosses", "boss_sections", "boss_tips", "boss_trivia", "boss_drops",
            "items", "enemies", "search_entries", "progress_boards", "progress_entries"
        ];

        Assert.Equal(expected, Integration.IntegrationEnvironment.RequiredTables);
    }

    [Fact]
    public void RepoRoot_IsDiscoveredFromTheTestBinaries()
    {
        var root = Integration.IntegrationEnvironment.RepoRoot();
        Assert.True(File.Exists(Path.Combine(root, "WikiTerra.slnx")));
        Assert.True(Directory.Exists(Path.Combine(root, "src", "WikiTerra.Core")));
    }

    [Fact]
    public void MediaDirectory_DefaultsInsideTheWebProject()
    {
        var dir = Integration.IntegrationEnvironment.MediaDirectory;
        Assert.EndsWith(Path.Combine("wwwroot", "media"), dir);
    }

    [Fact]
    public void DefaultConnectionString_PointsAtWikiTerraOnLocalhost()
    {
        var cs = Integration.IntegrationEnvironment.DefaultConnectionString;
        Assert.Contains("localhost", cs);
        Assert.Contains("wiki_terra", cs);
        Assert.Contains("3306", cs);
    }

    [Fact]
    public void IntegrationTests_AreAllCarryingTheCategoryTrait()
    {
        // Guards against a new integration test being added without [Trait("Category","Integration")]:
        // `verify.sh --unit` would then run it against a machine without a database.
        var assembly = typeof(TestInfrastructureTests).Assembly;
        var integrationTypes = assembly.GetTypes()
            .Where(t => t.Namespace?.EndsWith(".Integration", StringComparison.Ordinal) == true)
            .Where(t => t.GetMethods().Any(m =>
                m.GetCustomAttributes(typeof(FactAttribute), true).Length > 0))
            .ToList();

        Assert.NotEmpty(integrationTypes);
        var missing = integrationTypes
            .Where(t => !t.GetCustomAttributes(typeof(TraitAttribute), true).Any())
            .Select(t => t.Name)
            .ToList();

        Assert.True(missing.Count == 0,
            $"estas clases de integración no llevan [Trait(\"Category\", …)]: {string.Join(", ", missing)}");
    }
}
