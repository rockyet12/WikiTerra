using WikiTerra.Core.Domain;
using WikiTerra.Core.Primitives;

namespace WikiTerra.Tests.Unit;

/// <summary>
/// Terraria defense math. Anchored on real game data:
/// Eye of Cthulhu deals 15 / 30 / 45 (Classic/Expert/Master) and the classic tutorial
/// player build sits at 12 defense.
/// </summary>
public sealed class DefenseCalculatorTests
{
    [Theory]
    [InlineData(GameDifficulty.Journey, 0.5)]
    [InlineData(GameDifficulty.Classic, 0.5)]
    [InlineData(GameDifficulty.Expert, 0.75)]
    [InlineData(GameDifficulty.Master, 1.0)]
    public void FactorFor_ReturnsOfficialMultiplier(GameDifficulty difficulty, double expected)
        => Assert.Equal(expected, DefenseCalculator.FactorFor(difficulty));

    [Fact]
    public void FactorFor_UnknownEnumValue_FallsBackToClassicFactor()
        => Assert.Equal(0.5, DefenseCalculator.FactorFor((GameDifficulty)99));

    // --- NetDamage: floor(attack - defense * f), minimum 1 -------------------------------

    [Theory]
    // Eye of Cthulhu damage (15/30/45) against 12 defense.
    [InlineData(15, 12, GameDifficulty.Classic, 9)]   // 15 - 6   = 9
    [InlineData(30, 12, GameDifficulty.Classic, 24)]  // 30 - 6   = 24
    [InlineData(45, 12, GameDifficulty.Classic, 39)]  // 45 - 6   = 39
    [InlineData(15, 12, GameDifficulty.Journey, 9)]
    [InlineData(30, 12, GameDifficulty.Journey, 24)]
    [InlineData(15, 12, GameDifficulty.Expert, 6)]    // 15 - 9   = 6
    [InlineData(30, 12, GameDifficulty.Expert, 21)]   // 30 - 9   = 21
    [InlineData(45, 12, GameDifficulty.Expert, 36)]   // 45 - 9   = 36
    [InlineData(15, 12, GameDifficulty.Master, 3)]    // 15 - 12  = 3
    [InlineData(30, 12, GameDifficulty.Master, 18)]   // 30 - 12  = 18
    [InlineData(45, 12, GameDifficulty.Master, 33)]   // 45 - 12  = 33
    public void NetDamage_AppliesDifficultyFactor(int attack, int defense, GameDifficulty difficulty, int expected)
        => Assert.Equal(expected, DefenseCalculator.NetDamage(attack, defense, difficulty));

    [Theory]
    [InlineData(100, 33, GameDifficulty.Classic, 83)]  // 100 - 16.5 = 83.5 -> floor 83
    [InlineData(101, 33, GameDifficulty.Classic, 84)]  // 101 - 16.5 = 84.5 -> floor 84
    [InlineData(100, 33, GameDifficulty.Expert, 75)]   // 100 - 24.75 = 75.25 -> floor 75
    [InlineData(10, 3, GameDifficulty.Expert, 7)]      // 10 - 2.25 = 7.75 -> floor 7
    [InlineData(10, 1, GameDifficulty.Expert, 9)]      // 10 - 0.75 = 9.25 -> floor 9
    public void NetDamage_UsesFloorNotRound(int attack, int defense, GameDifficulty difficulty, int expected)
        => Assert.Equal(expected, DefenseCalculator.NetDamage(attack, defense, difficulty));

    [Theory]
    [InlineData(1, 100, GameDifficulty.Classic)]
    [InlineData(1, 100, GameDifficulty.Expert)]
    [InlineData(1, 100, GameDifficulty.Master)]
    [InlineData(15, 120, GameDifficulty.Master)]
    [InlineData(45, 999, GameDifficulty.Master)]
    public void NetDamage_IsNeverBelowOne(int attack, int defense, GameDifficulty difficulty)
        => Assert.Equal(1, DefenseCalculator.NetDamage(attack, defense, difficulty));

    [Fact]
    public void NetDamage_ZeroDefense_ReturnsRawDamage()
        => Assert.Equal(45, DefenseCalculator.NetDamage(45, 0, GameDifficulty.Master));

    [Fact]
    public void NetDamage_ZeroDamage_IsClampedToOne()
        => Assert.Equal(1, DefenseCalculator.NetDamage(0, 0, GameDifficulty.Master));

    [Fact]
    public void NetDamage_ZeroDamageWithDefense_IsClampedToOne()
        => Assert.Equal(1, DefenseCalculator.NetDamage(0, 50, GameDifficulty.Master));

    [Fact]
    public void NetDamage_NegativeDamage_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DefenseCalculator.NetDamage(-1, 12, GameDifficulty.Master));

    [Fact]
    public void NetDamage_NegativeDefense_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DefenseCalculator.NetDamage(45, -1, GameDifficulty.Master));

    [Fact]
    public void NetDamage_MaxInt_DoesNotOverflow()
    {
        var net = DefenseCalculator.NetDamage(int.MaxValue, 0, GameDifficulty.Master);
        Assert.Equal(int.MaxValue, net);
    }

    // --- Absorbed -----------------------------------------------------------------------

    [Theory]
    [InlineData(45, 12, GameDifficulty.Master, 12)]   // 45 -> 33, absorbed 12
    [InlineData(45, 12, GameDifficulty.Expert, 9)]    // 45 -> 36, absorbed 9
    [InlineData(45, 12, GameDifficulty.Classic, 6)]   // 45 -> 39, absorbed 6
    [InlineData(45, 12, GameDifficulty.Journey, 6)]
    public void Absorbed_ReturnsDifferenceBetweenRawAndNet(int attack, int defense, GameDifficulty difficulty, int expected)
        => Assert.Equal(expected, DefenseCalculator.Absorbed(attack, defense, difficulty));

    [Fact]
    public void Absorbed_IsNeverNegative() // 0 raw damage, clamped net damage of 1
        => Assert.Equal(0, DefenseCalculator.Absorbed(0, 0, GameDifficulty.Master));

    [Fact]
    public void Absorbed_WhenDefenseOverkills_FloorsAtTheOnePointMinimum()
        // 10 raw - 500 defense clamps net to 1, so 9 of the 10 points are absorbed.
        => Assert.Equal(9, DefenseCalculator.Absorbed(10, 500, GameDifficulty.Master));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 50)]
    [InlineData(1, 200)]
    public void Absorbed_NeverExceedsRawDamage(int attack, int defense)
    {
        var absorbed = DefenseCalculator.Absorbed(attack, defense, GameDifficulty.Master);
        Assert.InRange(absorbed, 0, attack);
    }

    [Fact]
    public void Absorbed_PlusNet_EqualsRaw_WhenDamageExceedsDefense()
    {
        const int attack = 45, defense = 12;
        var net = DefenseCalculator.NetDamage(attack, defense, GameDifficulty.Expert);
        var absorbed = DefenseCalculator.Absorbed(attack, defense, GameDifficulty.Expert);
        Assert.Equal(attack, net + absorbed);
    }

    // --- HitsSurvived -------------------------------------------------------------------

    [Theory]
    // 100 HP player vs Eye of Cthulhu (45 damage) with 12 defense.
    [InlineData(100, 45, 12, GameDifficulty.Master, 4)]   // 33 per hit -> 4 hits (3*33 = 99)
    [InlineData(100, 45, 12, GameDifficulty.Expert, 3)]   // 36 per hit -> 3 hits (108)
    [InlineData(100, 45, 12, GameDifficulty.Classic, 3)]  // 39 per hit -> 3 hits (117)
    [InlineData(500, 45, 12, GameDifficulty.Master, 16)]  // ceil(500/33) = 16
    [InlineData(100, 15, 12, GameDifficulty.Master, 34)]  // 3 per hit -> ceil(100/3) = 34
    public void HitsSurvived_CeilsHealthOverPerHit(int maxHealth, int attack, int defense, GameDifficulty difficulty, int expected)
        => Assert.Equal(expected, DefenseCalculator.HitsSurvived(maxHealth, attack, defense, difficulty));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-500)]
    public void HitsSurvived_NonPositiveHealth_ReturnsZero(int maxHealth)
        => Assert.Equal(0, DefenseCalculator.HitsSurvived(maxHealth, 45, 12, GameDifficulty.Master));

    [Fact]
    public void HitsSurvived_OverwhelmingDefense_ReturnsOneHitPerHealthPoint()
        => Assert.Equal(1000, DefenseCalculator.HitsSurvived(1000, 15, 60, GameDifficulty.Classic));

    [Fact]
    public void HitsSurvived_NegativeAttack_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DefenseCalculator.HitsSurvived(100, -5, 12, GameDifficulty.Master));

    [Fact]
    public void HitsSurvived_LethalDamage_ReturnsOne()
        => Assert.Equal(1, DefenseCalculator.HitsSurvived(1, 500, 0, GameDifficulty.Master));

    // --- RandomizedDamage ---------------------------------------------------------------

    [Theory]
    [InlineData(15, 13, 17)]   // 12.75 / 17.25
    [InlineData(30, 26, 35)]   // 25.5  / 34.5  (away from zero)
    [InlineData(45, 38, 52)]   // 38.25 / 51.75
    [InlineData(100, 85, 115)]
    [InlineData(0, 0, 0)]
    public void RandomizedDamage_AppliesFifteenPercentBand(int attack, int low, int high)
    {
        var (actualLow, actualHigh) = DefenseCalculator.RandomizedDamage(attack);
        Assert.Equal(low, actualLow);
        Assert.Equal(high, actualHigh);
    }

    [Fact]
    public void RandomizedDamage_BandContainsBaseDamage()
    {
        for (var damage = 1; damage <= 200; damage++)
        {
            var (low, high) = DefenseCalculator.RandomizedDamage(damage);
            Assert.True(low <= damage, $"low {low} > {damage}");
            Assert.True(high >= damage, $"high {high} < {damage}");
        }
    }

    [Fact]
    public void RandomizedDamage_NegativeInput_YieldsInvertedBand()
    {
        // Documented quirk (see bug note): RandomizedDamage does not validate its input, and for
        // negative damage the "low" bound ends up above the "high" bound.
        var (low, high) = DefenseCalculator.RandomizedDamage(-10);
        Assert.True(low > high, $"expected an inverted band for negative input, got ({low}, {high})");
    }

    // --- Cross-checks with real data ----------------------------------------------------

    [Fact]
    public void MasterMode_EyeOfCthulhu_KillsUnequippedPlayerInThreeHits()
    {
        // 100 HP, no defense, 45 raw damage: 2 hits = 90 (survives), 3 hits = 135 (dead).
        // The raw attack value does not change with difficulty, only the defense factor does,
        // so with zero defense Classic/Expert/Master all take three hits.
        Assert.Equal(3, DefenseCalculator.HitsSurvived(100, 45, 0, GameDifficulty.Master));
        Assert.Equal(3, DefenseCalculator.HitsSurvived(100, 45, 0, GameDifficulty.Expert));
        Assert.Equal(3, DefenseCalculator.HitsSurvived(100, 45, 0, GameDifficulty.Classic));
    }

    [Fact]
    public void SameArmorValue_AbsorbsMoreAsTheFactorGrows()
    {
        // Per the fixed contract the factor is 0.5 / 0.75 / 1.0, so a point of defense is worth
        // more raw damage absorbed on Expert than on Classic, and more on Master than on Expert.
        var classic = DefenseCalculator.Absorbed(45, 20, GameDifficulty.Classic);
        var expert = DefenseCalculator.Absorbed(45, 20, GameDifficulty.Expert);
        var master = DefenseCalculator.Absorbed(45, 20, GameDifficulty.Master);

        Assert.True(classic <= expert, $"Classic absorbed {classic} > Expert {expert}");
        Assert.True(expert <= master, $"Expert absorbed {expert} > Master {master}");
        Assert.Equal(10, classic);
        Assert.Equal(15, expert);
        Assert.Equal(20, master);
    }

    [Fact]
    public void HigherDefense_NeverIncreasesNetDamage()
    {
        for (var defense = 0; defense < 60; defense++)
        {
            var current = DefenseCalculator.NetDamage(45, defense, GameDifficulty.Master);
            var next = DefenseCalculator.NetDamage(45, defense + 1, GameDifficulty.Master);
            Assert.True(next <= current, $"defense {defense + 1} took more damage ({next}) than {defense} ({current})");
        }
    }

    [Fact]
    public void DefenseFromArmor_ReducesHitsTaken()
    {
        var naked = DefenseCalculator.HitsSurvived(100, 45, 0, GameDifficulty.Master);
        var armored = DefenseCalculator.HitsSurvived(100, 45, 12, GameDifficulty.Master);
        Assert.True(armored > naked, "12 defense must let the player survive more hits on Master");
    }
}
