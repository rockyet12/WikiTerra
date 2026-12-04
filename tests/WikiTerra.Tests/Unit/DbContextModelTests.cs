using Microsoft.EntityFrameworkCore;
using WikiTerra.Data;

namespace WikiTerra.Tests.Unit;

/// <summary>
/// The EF model is a contract too: table names, unique indexes and column lengths are what
/// the importer and the raw-SQL integration checks rely on. Validated without a database.
/// </summary>
public sealed class DbContextModelTests
{
    private static WikiTerraDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<WikiTerraDbContext>()
            .UseInMemoryDatabase("model-" + Guid.NewGuid())
            .Options;
        return new WikiTerraDbContext(options);
    }

    [Fact]
    public void Model_HasTheTenContractTables()
    {
        using var context = CreateContext();

        var tables = context.Model.GetEntityTypes()
            .Select(e => e.GetTableName())
            .Where(t => t is not null)
            .ToHashSet();

        string[] expected =
        [
            "bosses", "boss_sections", "boss_tips", "boss_trivia", "boss_drops",
            "items", "enemies", "search_entries", "progress_boards", "progress_entries"
        ];

        foreach (var table in expected)
            Assert.Contains(table, tables);
    }

    [Fact]
    public void Model_BossSlugIsUniqueAndRequired()
    {
        using var context = CreateContext();
        var boss = context.Model.FindEntityType("WikiTerra.Core.Entities.Boss")!;
        var slug = boss.FindProperty("Slug")!;

        Assert.False(slug.IsNullable);
        Assert.Equal(160, slug.GetMaxLength());
        Assert.Contains(boss.GetIndexes(), i => i.IsUnique && i.Properties.Count == 1 && i.Properties[0].Name == "Slug");
    }

    [Fact]
    public void Model_SearchEntryIsUniquePerKindAndSlug()
    {
        using var context = CreateContext();
        var entry = context.Model.FindEntityType("WikiTerra.Core.Entities.SearchEntry")!;

        Assert.Contains(entry.GetIndexes(), i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["Kind", "Slug"]));
    }

    [Fact]
    public void Model_ProgressEntryIsUniquePerBoardAndBoss()
    {
        using var context = CreateContext();
        var entry = context.Model.FindEntityType("WikiTerra.Core.Entities.ProgressEntry")!;

        Assert.Contains(entry.GetIndexes(), i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["ProgressBoardId", "BossSlug"]));
    }

    [Fact]
    public void Model_ProgressBoardTokenIsUnique()
    {
        using var context = CreateContext();
        var board = context.Model.FindEntityType("WikiTerra.Core.Entities.ProgressBoard")!;

        Assert.Contains(board.GetIndexes(), i => i.IsUnique && i.Properties[0].Name == "Token");
    }

    [Fact]
    public void Model_BossChildrenCascadeDelete()
    {
        using var context = CreateContext();

        foreach (var child in new[]
                 {
                     "WikiTerra.Core.Entities.BossSection",
                     "WikiTerra.Core.Entities.BossTip",
                     "WikiTerra.Core.Entities.BossTrivia",
                     "WikiTerra.Core.Entities.BossDrop"
                 })
        {
            var entity = context.Model.FindEntityType(child)!;
            var fk = Assert.Single(entity.GetForeignKeys());
            Assert.Equal(DeleteBehavior.Cascade, fk.DeleteBehavior);
        }
    }

    [Fact]
    public void Model_LongTextColumnsUseTextTypes()
    {
        using var context = CreateContext();
        var boss = context.Model.FindEntityType("WikiTerra.Core.Entities.Boss")!;

        // Read the configured column type annotation directly: the InMemory provider has no
        // relational type mapping, so IProperty.GetColumnType() cannot be used here.
        static string? ColumnType(Microsoft.EntityFrameworkCore.Metadata.IProperty property)
            => property.FindAnnotation(Microsoft.EntityFrameworkCore.Metadata.RelationalAnnotationNames.ColumnType)
                ?.Value as string;

        Assert.Equal("text", ColumnType(boss.FindProperty("Summary")!));
        Assert.Equal("text", ColumnType(boss.FindProperty("Summoning")!));
        Assert.Equal("mediumtext",
            ColumnType(context.Model.FindEntityType("WikiTerra.Core.Entities.BossSection")!.FindProperty("Body")!));
        Assert.Equal("mediumtext",
            ColumnType(context.Model.FindEntityType("WikiTerra.Core.Entities.SearchEntry")!.FindProperty("Body")!));
    }

    [Fact]
    public void Model_CanPersistEyeOfCthulhuWithoutADatabase()
    {
        using var context = CreateContext();
        var boss = new WikiTerra.Core.Entities.Boss
        {
            Slug = "eye-of-cthulhu",
            Name = "Eye of Cthulhu",
            LifeClassic = 2800,
            LifeExpert = 3640,
            LifeMaster = 4641,
            DamageClassic = 15,
            DamageExpert = 30,
            DamageMaster = 45,
            Defense = 12,
            SortOrder = 1,
            Summary = "The Eye of Cthulhu is a pre-Hardmode boss."
        };
        boss.Drops.Add(new WikiTerra.Core.Entities.BossDrop { Name = "Demonite Ore", Quantity = "30-87", Rate = "100%" });

        context.Bosses.Add(boss);
        context.SaveChanges();

        var reloaded = context.Bosses.Include(b => b.Drops).Single();
        Assert.Equal(2800, reloaded.LifeClassic);
        Assert.Single(reloaded.Drops);
    }
}
