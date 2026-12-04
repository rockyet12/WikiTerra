using WikiTerra.Core.Domain;
using WikiTerra.Core.Text;

namespace WikiTerra.Tests.Unit;

/// <summary>
/// Canonical vanilla boss order. Used to sort the checklist, the boss grid and timelines,
/// so it must be stable and total (every unknown slug sorts last).
/// </summary>
public sealed class ProgressionTests
{
    [Theory]
    [InlineData("king-slime", 0)]
    [InlineData("eye-of-cthulhu", 1)]
    [InlineData("eater-of-worlds", 2)]
    [InlineData("brain-of-cthulhu", 3)]
    [InlineData("queen-bee", 4)]
    [InlineData("skeletron", 5)]
    [InlineData("deerclops", 6)]
    [InlineData("wall-of-flesh", 7)]
    [InlineData("queen-slime", 8)]
    [InlineData("the-twins", 9)]
    [InlineData("the-destroyer", 10)]
    [InlineData("skeletron-prime", 11)]
    [InlineData("plantera", 12)]
    [InlineData("golem", 13)]
    [InlineData("duke-fishron", 14)]
    [InlineData("empress-of-light", 15)]
    [InlineData("lunatic-cultist", 16)]
    [InlineData("moon-lord", 17)]
    public void IndexOf_ReturnsCanonicalPosition(string slug, int expected)
        => Assert.Equal(expected, Progression.IndexOf(slug));

    [Theory]
    [InlineData("martian-saucer")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("EYE-OF-CTHULHU")]
    [InlineData("santa-nk1")]
    public void IndexOf_UnknownSlug_ReturnsIntMaxValue(string slug)
        => Assert.Equal(int.MaxValue, Progression.IndexOf(slug));

    [Fact]
    public void IndexOf_Null_ReturnsIntMaxValue()
        => Assert.Equal(int.MaxValue, Progression.IndexOf(null!));

    [Fact]
    public void Slugs_HasEighteenEntriesWithNoDuplicates()
    {
        Assert.Equal(18, Progression.Slugs.Count);
        Assert.Equal(18, Progression.Slugs.Distinct().Count());
    }

    [Fact]
    public void Slugs_AreAllAlreadySlugified()
    {
        foreach (var slug in Progression.Slugs)
            Assert.Equal(slug, WikiText.Slugify(slug));
    }

    [Fact]
    public void Slugs_IndexOfMatchesPositionForEveryEntry()
    {
        for (var i = 0; i < Progression.Slugs.Count; i++)
            Assert.Equal(i, Progression.IndexOf(Progression.Slugs[i]));
    }

    [Fact]
    public void Slugs_EyeOfCthulhuImmediatelyFollowsKingSlime()
    {
        Assert.Equal(Progression.IndexOf("king-slime") + 1, Progression.IndexOf("eye-of-cthulhu"));
    }

    [Fact]
    public void Slugs_MoonLordIsLast()
    {
        Assert.Equal("moon-lord", Progression.Slugs[^1]);
        Assert.Equal(Progression.Slugs.Count - 1, Progression.IndexOf("moon-lord"));
    }

    [Fact]
    public void Slugs_WallOfFleshSeparatesPreHardmodeFromHardmode()
    {
        var wall = Progression.IndexOf("wall-of-flesh");
        Assert.All(Progression.Slugs.Take(wall + 1),
            s => Assert.True(Progression.IndexOf(s) <= wall));
        Assert.All(Progression.Slugs.Skip(wall + 1).Where(s => s != "queen-slime"),
            s => Assert.True(Progression.IndexOf(s) > wall));
    }

    [Fact]
    public void Ordering_UnknownSlugsSortLast()
    {
        var shuffled = new[] { "moon-lord", "unknown-boss", "eye-of-cthulhu", "king-slime" };

        var ordered = shuffled.OrderBy(Progression.IndexOf).ToList();

        Assert.Equal(["king-slime", "eye-of-cthulhu", "moon-lord", "unknown-boss"], ordered);
    }

    [Fact]
    public void Ordering_IsStableAndDeterministic()
    {
        var input = Progression.Slugs.ToArray();
        var a = input.OrderBy(Progression.IndexOf).ToList();
        var b = input.Reverse().OrderBy(Progression.IndexOf).ToList();

        Assert.Equal(a, b);
    }
}
