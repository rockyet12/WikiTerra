using WikiTerra.Core.Primitives;

namespace WikiTerra.Core.Domain;

/// <summary>
/// Implements the Terraria defense formula:
/// net damage = floor(attackDamage - defense * factor), with a minimum of 1.
/// The factor is 0.5 on Classic/Journey, 0.75 on Expert and 1.0 on Master.
/// </summary>
public static class DefenseCalculator
{
    public static double FactorFor(GameDifficulty difficulty) => difficulty switch
    {
        GameDifficulty.Journey => 0.5,
        GameDifficulty.Classic => 0.5,
        GameDifficulty.Expert => 0.75,
        GameDifficulty.Master => 1.0,
        _ => 0.5
    };

    public static int NetDamage(int attackDamage, int defense, GameDifficulty difficulty)
    {
        if (attackDamage < 0) throw new ArgumentOutOfRangeException(nameof(attackDamage));
        if (defense < 0) throw new ArgumentOutOfRangeException(nameof(defense));

        var factor = FactorFor(difficulty);
        var net = (int)Math.Floor(attackDamage - defense * factor);
        return Math.Max(1, net);
    }

    /// <summary>Damage absorbed by defense for a single hit (never below zero).</summary>
    public static int Absorbed(int attackDamage, int defense, GameDifficulty difficulty)
        => Math.Max(0, attackDamage - NetDamage(attackDamage, defense, difficulty));

    /// <summary>How many hits of the given raw damage a player with this defense survives.</summary>
    public static int HitsSurvived(int maxHealth, int attackDamage, int defense, GameDifficulty difficulty)
    {
        if (maxHealth <= 0) return 0;
        var perHit = NetDamage(attackDamage, defense, difficulty);
        return (maxHealth + perHit - 1) / perHit;
    }

    /// <summary>
    /// Damage randomization applied by the game before defense: +/-15%.
    /// Returns the low and high inclusive bounds.
    /// </summary>
    public static (int Low, int High) RandomizedDamage(int attackDamage)
    {
        var low = (int)Math.Round(attackDamage * 0.85, MidpointRounding.AwayFromZero);
        var high = (int)Math.Round(attackDamage * 1.15, MidpointRounding.AwayFromZero);
        return (low, high);
    }
}
