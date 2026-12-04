using WikiTerra.Core.Dtos;
using WikiTerra.Core.Primitives;

namespace WikiTerra.Tests.Unit;

/// <summary>Contract-level behaviour of the DTOs the Web layer binds to.</summary>
public sealed class DtoTests
{
    private static BossSummaryDto Eye() => new(
        "eye-of-cthulhu", "Eye of Cthulhu", "Eye_of_Cthulhu.png", "PreHardmode", 1, "Surface",
        LifeClassic: 2800, LifeExpert: 3640, LifeMaster: 4641,
        DamageClassic: 15, DamageExpert: 30, DamageMaster: 45);

    [Theory]
    [InlineData(GameDifficulty.Journey, 2800, 15)]
    [InlineData(GameDifficulty.Classic, 2800, 15)]
    [InlineData(GameDifficulty.Expert, 3640, 30)]
    [InlineData(GameDifficulty.Master, 4641, 45)]
    public void BossSummary_ModeAccessors_MapDifficultyCorrectly(
        GameDifficulty difficulty, double expectedLife, double expectedDamage)
    {
        var eye = Eye();

        Assert.Equal(expectedLife, eye.LifeFor(difficulty));
        Assert.Equal(expectedDamage, eye.DamageFor(difficulty));
    }

    [Fact]
    public void BossSummary_UnknownDifficulty_FallsBackToClassic()
    {
        var eye = Eye();
        Assert.Equal(2800, eye.LifeFor((GameDifficulty)42));
        Assert.Equal(15, eye.DamageFor((GameDifficulty)42));
    }

    [Fact]
    public void BossSummary_NullLifeForMode_ReturnsNull()
    {
        var boss = Eye() with { LifeExpert = null };
        Assert.Null(boss.LifeFor(GameDifficulty.Expert));
    }

    [Theory]
    [InlineData(0, 10, 1, 0)]
    [InlineData(1, 10, 1, 1)]
    [InlineData(10, 10, 1, 1)]
    [InlineData(11, 10, 1, 2)]
    [InlineData(10, 10, 10, 1)]
    [InlineData(25, 10, 10, 3)]
    [InlineData(100, 25, 50, 4)]
    public void PagedResult_TotalPagesRoundsUp(int total, int pageSize, int page, int expectedPages)
    {
        var result = new PagedResult<int>([], total, page, pageSize);
        Assert.Equal(expectedPages, result.TotalPages);
    }

    [Fact]
    public void PagedResult_NonPositivePageSize_YieldsZeroPages()
    {
        Assert.Equal(0, new PagedResult<int>([], 100, 1, 0).TotalPages);
    }

    [Fact]
    public void PagedResult_NavigationFlags()
    {
        Assert.False(new PagedResult<int>([], 100, 1, 10).HasPrevious);
        Assert.True(new PagedResult<int>([], 100, 2, 10).HasPrevious);
        Assert.True(new PagedResult<int>([], 100, 1, 10).HasNext);
        Assert.False(new PagedResult<int>([], 100, 10, 10).HasNext);
        Assert.False(new PagedResult<int>([], 0, 1, 10).HasNext);
    }

    [Fact]
    public void PagedResult_EmptyIsConsistent()
    {
        var empty = new PagedResult<ItemDto>([], 0, 1, 20);
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalPages);
        Assert.False(empty.HasPrevious);
        Assert.False(empty.HasNext);
    }

    [Fact]
    public void SearchFilters_DefaultsAreAllNull()
    {
        var filters = new SearchFilters();
        Assert.Null(filters.Kind);
        Assert.Null(filters.Tier);
        Assert.Null(filters.Environment);
        Assert.Null(filters.Hardmode);
    }

    [Fact]
    public void ProgressBoardDto_CarriesEntries()
    {
        var board = new ProgressBoardDto("token", "Roque", DateTime.UtcNow,
            [new ProgressEntryDto("eye-of-cthulhu", true, 2, "easy")]);

        var entry = Assert.Single(board.Entries);
        Assert.Equal("eye-of-cthulhu", entry.BossSlug);
        Assert.True(entry.Defeated);
        Assert.Equal(2, entry.Deaths);
        Assert.Equal("easy", entry.Notes);
    }

    [Fact]
    public void Primitives_HaveStableNumericValues()
    {
        Assert.Equal(0, (int)GameDifficulty.Journey);
        Assert.Equal(1, (int)GameDifficulty.Classic);
        Assert.Equal(2, (int)GameDifficulty.Expert);
        Assert.Equal(3, (int)GameDifficulty.Master);

        Assert.Equal(0, (int)SearchEntityKind.Boss);
        Assert.Equal(1, (int)SearchEntityKind.Item);
        Assert.Equal(2, (int)SearchEntityKind.Enemy);
        Assert.Equal(3, (int)SearchEntityKind.Guide);

        Assert.Equal(0, (int)DropMode.Normal);
        Assert.Equal(1, (int)DropMode.Expert);
        Assert.Equal(2, (int)DropMode.Master);
    }
}
