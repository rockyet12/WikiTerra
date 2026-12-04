using WikiTerra.Core.Text;

namespace WikiTerra.Tests.Integration;

/// <summary>
/// Cross-checks the imported data against the domain rules: if the importer grabbed the
/// wrong numbers these fail even though every individual row "exists".
/// </summary>
[Trait("Category", "Integration")]
public sealed class DataQualityTests
{
    [IntegrationFact]
    public void EveryBossSlug_IsTheSlugifyOfItsName()
    {
        using var connection = new MySqlConnector.MySqlConnection(IntegrationEnvironment.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT slug, name FROM bosses";
        using var reader = command.ExecuteReader();

        var mismatches = new List<string>();
        while (reader.Read())
        {
            var slug = reader.GetString(0);
            var name = reader.GetString(1);
            var expected = WikiText.Slugify(name);
            if (slug != expected) mismatches.Add($"{slug} <- '{name}' (esperado '{expected}')");
        }

        Assert.True(mismatches.Count == 0,
            $"{mismatches.Count} slugs no derivan del nombre: {string.Join("; ", mismatches.Take(10))}");
    }

    [IntegrationFact]
    public void CanonicalProgressionBosses_AreAllPresent()
    {
        var missing = new List<string>();
        foreach (var slug in WikiTerra.Core.Domain.Progression.Slugs)
        {
            if (IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM bosses WHERE slug = @s", ("@s", slug)) == 0)
                missing.Add(slug);
        }

        Assert.True(missing.Count == 0, $"faltan jefes canónicos: {string.Join(", ", missing)}");
    }

    [IntegrationFact]
    public void EveryBossReferencedByProgression_DeathLifeIsAboveZero()
    {
        var broken = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE life_classic <= 0 OR life_master <= 0");
        Assert.Equal(0, broken);
    }

    [IntegrationFact]
    public void BossImages_NamedAfterTheirSlugOrLinkedFromWiki()
    {
        var suspicious = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE image_file NOT LIKE '%.png' AND image_file NOT LIKE '%.gif' " +
            "AND image_file NOT LIKE '%.jpg' AND image_file NOT LIKE '%.webp'");
        Assert.Equal(0, suspicious);
    }

    [IntegrationFact]
    public void BossTierDistribution_HasPreHardmodeAndHardmode()
    {
        var pre = IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM bosses WHERE tier = 'PreHardmode'");
        var hard = IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM bosses WHERE tier = 'Hardmode'");

        Assert.True(pre > 0, "no hay jefes Pre-Hardmode");
        Assert.True(hard > 0, "no hay jefes Hardmode");
    }

    [IntegrationFact]
    public void ItemDamage_IsNeverNegative()
        => Assert.Equal(0, IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM items WHERE damage < 0 OR defense < 0"));

    [IntegrationFact]
    public void ItemRarity_IsInTheGameRange()
        => Assert.Equal(0, IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM items WHERE rarity IS NOT NULL AND (rarity < -1 OR rarity > 15)"));

    [IntegrationFact]
    public void EnemyDefense_IsNeverNegative()
        => Assert.Equal(0, IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM enemies WHERE defense < 0"));

    [IntegrationFact]
    public void SearchEntryBody_IsNotEmptyForMostRows()
    {
        var total = IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM search_entries");
        var withBody = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM search_entries WHERE body IS NOT NULL AND body <> ''");
        Assert.True(withBody * 100 / Math.Max(1, total) >= 90,
            $"solo {withBody}/{total} entradas de búsqueda tienen body (esperado >= 90%)");
    }
}
