using WikiTerra.Core.Primitives;

namespace WikiTerra.Tests.Integration;

/// <summary>
/// Imported-data contract: what the importer must have left in MariaDB. Uses raw SQL so a
/// failure points at the data, not at EF translation.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DatabaseContentTests
{
    [IntegrationFact]
    public void Bosses_AtLeast25Rows()
        => Assert.True(IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM bosses") >= 25,
            $"bosses tiene {IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM bosses")} filas (esperado >= 25)");

    [IntegrationFact]
    public void Items_MoreThan5000Rows()
        => Assert.True(IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM items") > 5000,
            $"items tiene {IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM items")} filas (esperado > 5000)");

    [IntegrationFact]
    public void Enemies_MoreThan300Rows()
        => Assert.True(IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM enemies") > 300,
            $"enemies tiene {IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM enemies")} filas (esperado > 300)");

    [IntegrationFact]
    public void SearchEntries_MoreThan5000Rows()
        => Assert.True(IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM search_entries") > 5000,
            $"search_entries tiene {IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM search_entries")} filas (esperado > 5000)");

    [IntegrationFact]
    public void Bosses_AllHaveImages()
    {
        var missing = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE image_file IS NULL OR image_file = ''");
        Assert.Equal(0, missing);
    }

    [IntegrationFact]
    public void Bosses_LifeColumnsArePopulatedForEveryMode()
    {
        var incomplete = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE life_classic IS NULL OR life_expert IS NULL OR life_master IS NULL");
        Assert.Equal(0, incomplete);
    }

    [IntegrationFact]
    public void Bosses_MasterLifeIsAtLeastClassicLife()
    {
        // Game rule: Master Mode multiplies boss HP. Any violation is an import/parse bug.
        var violations = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE life_master < life_classic");
        Assert.Equal(0, violations);
    }

    [IntegrationFact]
    public void Bosses_ExpertLifeIsAtLeastClassicLife()
    {
        var violations = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE life_expert < life_classic");
        Assert.Equal(0, violations);
    }

    [IntegrationFact]
    public void Bosses_TierIsAlwaysAKnownValue()
    {
        var tiers = new[]
        {
            nameof(ContentTier.PreHardmode), nameof(ContentTier.Hardmode),
            nameof(ContentTier.PostMoonLord), nameof(ContentTier.Event), nameof(ContentTier.Other)
        };
        var placeholders = string.Join(",", tiers.Select((_, i) => $"@t{i}"));
        var bad = IntegrationEnvironment.Scalar(
            $"SELECT COUNT(*) FROM bosses WHERE tier IS NULL OR tier NOT IN ({placeholders})",
            tiers.Select((t, i) => ($"@t{i}", (object)t)).ToArray());
        Assert.Equal(0, bad);
    }

    [IntegrationFact]
    public void Bosses_SlugsAreUniqueAndSlugFormed()
    {
        var duplicates = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM (SELECT slug FROM bosses GROUP BY slug HAVING COUNT(*) > 1) d");
        Assert.Equal(0, duplicates);

        var badSlugs = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE slug REGEXP '[^a-z0-9-]' OR slug LIKE '-%' OR slug LIKE '%--%'");
        Assert.Equal(0, badSlugs);
    }

    [IntegrationFact]
    public void Bosses_SortOrderIsUniqueSoTheGridIsDeterministic()
    {
        var duplicates = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM (SELECT sort_order FROM bosses GROUP BY sort_order HAVING COUNT(*) > 1) d");
        Assert.Equal(0, duplicates);
    }

    [IntegrationFact]
    public void Bosses_EyeOfCthulhu_HasRealStats()
    {
        Assert.Equal(1, IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE slug = 'eye-of-cthulhu'"));

        Assert.Equal(2800, IntegrationEnvironment.ScalarDouble(
            "SELECT life_classic FROM bosses WHERE slug = 'eye-of-cthulhu'"));
        Assert.Equal(3640, IntegrationEnvironment.ScalarDouble(
            "SELECT life_expert FROM bosses WHERE slug = 'eye-of-cthulhu'"));
        Assert.Equal(4641, IntegrationEnvironment.ScalarDouble(
            "SELECT life_master FROM bosses WHERE slug = 'eye-of-cthulhu'"));
        Assert.Equal(12, IntegrationEnvironment.ScalarDouble(
            "SELECT defense FROM bosses WHERE slug = 'eye-of-cthulhu'"));
        Assert.Equal(15, IntegrationEnvironment.ScalarDouble(
            "SELECT damage_classic FROM bosses WHERE slug = 'eye-of-cthulhu'"));
        Assert.Equal(30, IntegrationEnvironment.ScalarDouble(
            "SELECT damage_expert FROM bosses WHERE slug = 'eye-of-cthulhu'"));
        Assert.Equal(45, IntegrationEnvironment.ScalarDouble(
            "SELECT damage_master FROM bosses WHERE slug = 'eye-of-cthulhu'"));
    }

    [IntegrationFact]
    public void Bosses_EyeOfCthulhu_HasSummaryImageAndEnvironment()
    {
        Assert.True(IntegrationEnvironment.Scalar(
            "SELECT CHAR_LENGTH(summary) FROM bosses WHERE slug = 'eye-of-cthulhu'") > 200,
            "el resumen de Eye of Cthulhu es demasiado corto: el extracto no se importó");

        Assert.True(IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE slug = 'eye-of-cthulhu' AND image_file LIKE '%Eye%'") == 1,
            "image_file de Eye of Cthulhu no apunta a un archivo suyo");

        Assert.True(IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM bosses WHERE slug = 'eye-of-cthulhu' AND environment IS NOT NULL AND environment <> ''") == 1);
    }

    [IntegrationFact]
    public void Bosses_EyeOfCthulhu_HasDrops()
        => Assert.True(IntegrationEnvironment.Scalar(
                "SELECT COUNT(*) FROM boss_drops d JOIN bosses b ON b.id = d.boss_id WHERE b.slug = 'eye-of-cthulhu'") >= 3,
            "Eye of Cthulhu debería tener al menos 3 drops (Demonite/Crimtane Ore, Unholy/Crimson Arrow, Shield of Cthulhu...)");

    [IntegrationFact]
    public void Bosses_EyeOfCthulhu_HasTrivia()
        => Assert.True(IntegrationEnvironment.Scalar(
                "SELECT COUNT(*) FROM boss_trivia t JOIN bosses b ON b.id = t.boss_id WHERE b.slug = 'eye-of-cthulhu'") > 0,
            "Eye of Cthulhu debería tener al menos una entrada de trivia");

    [IntegrationFact]
    public void Bosses_EyeOfCthulhu_HasSectionsAndTips()
    {
        Assert.True(IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM boss_sections s JOIN bosses b ON b.id = s.boss_id WHERE b.slug = 'eye-of-cthulhu'") > 0,
            "Eye of Cthulhu debería tener secciones de artículo");
        Assert.True(IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM boss_tips t JOIN bosses b ON b.id = t.boss_id WHERE b.slug = 'eye-of-cthulhu'") > 0,
            "Eye of Cthulhu debería tener tips de estrategia");
    }

    [IntegrationFact]
    public void Drops_HaveNameAndAreLinkedToABoss()
    {
        var orphans = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM boss_drops d LEFT JOIN bosses b ON b.id = d.boss_id WHERE b.id IS NULL");
        Assert.Equal(0, orphans);

        var unnamed = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM boss_drops WHERE name IS NULL OR name = ''");
        Assert.Equal(0, unnamed);
    }

    [IntegrationFact]
    public void Drops_ModeValuesAreInRange()
    {
        var bad = IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM boss_drops WHERE mode NOT IN (0, 1, 2)");
        Assert.Equal(0, bad);
    }

    [IntegrationFact]
    public void Items_EveryRowHasNameAndItemId()
    {
        Assert.Equal(0, IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM items WHERE name IS NULL OR name = ''"));
        Assert.Equal(0, IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM items WHERE item_id IS NULL AND internal_name IS NULL"));
    }

    [IntegrationFact]
    public void Items_HaveExpectedTypes()
        => Assert.True(IntegrationEnvironment.Scalar(
                "SELECT COUNT(DISTINCT type) FROM items WHERE type IS NOT NULL AND type <> ''") >= 5,
            "items debería tener al menos 5 tipos distintos (Weapons, Tools, Armor...)");

    [IntegrationFact]
    public void Items_ThereAreSwordsToSearchFor()
        => Assert.True(IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM items WHERE name LIKE '%Sword%'") >= 10,
            "se esperaban >= 10 ítems con 'Sword' en el nombre");

    [IntegrationFact]
    public void Items_MostHaveImages()
    {
        var total = IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM items");
        var withImage = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM items WHERE image_file IS NOT NULL AND image_file <> ''");
        Assert.True(withImage * 100 / Math.Max(1, total) >= 80,
            $"solo {withImage}/{total} ítems tienen imagen (esperado >= 80%)");
    }

    [IntegrationFact]
    public void Enemies_EveryRowHasName()
        => Assert.Equal(0, IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM enemies WHERE name IS NULL OR name = ''"));

    [IntegrationFact]
    public void Enemies_AreDistinctFromBossesByFlag()
        => Assert.True(IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM enemies WHERE is_boss = 0") > 300,
            "se esperaban > 300 enemigos que no son jefes");

    [IntegrationFact]
    public void Enemies_HaveEnvironments()
        => Assert.True(IntegrationEnvironment.Scalar(
                "SELECT COUNT(DISTINCT environment) FROM enemies WHERE environment IS NOT NULL AND environment <> ''") >= 3,
            "enemies debería tener al menos 3 entornos distintos");

    [IntegrationFact]
    public void SearchEntries_CoverEveryKind()
    {
        var bosses = IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM search_entries WHERE kind = 0");
        var items = IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM search_entries WHERE kind = 1");
        var enemies = IntegrationEnvironment.Scalar("SELECT COUNT(*) FROM search_entries WHERE kind = 2");

        Assert.True(bosses >= 25, $"search_entries kind=Boss tiene {bosses} filas");
        Assert.True(items > 1000, $"search_entries kind=Item tiene {items} filas");
        Assert.True(enemies > 100, $"search_entries kind=Enemy tiene {enemies} filas");
    }

    [IntegrationFact]
    public void SearchEntries_HaveTitleAndKeywords()
    {
        Assert.Equal(0, IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM search_entries WHERE title IS NULL OR title = ''"));
        Assert.True(IntegrationEnvironment.Scalar(
                "SELECT COUNT(*) FROM search_entries WHERE keywords IS NOT NULL AND keywords <> ''") > 0,
            "search_entries.keywords está vacío en todas las filas");
    }

    [IntegrationFact]
    public void SearchEntries_HaveNoDuplicatesPerKindAndSlug()
    {
        var duplicates = IntegrationEnvironment.Scalar(
            "SELECT COUNT(*) FROM (SELECT kind, slug FROM search_entries GROUP BY kind, slug HAVING COUNT(*) > 1) d");
        Assert.Equal(0, duplicates);
    }
}
