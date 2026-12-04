using System.Globalization;
using WikiTerra.Core.Primitives;
using WikiTerra.Core.Text;

namespace WikiTerra.Web.Components.Shared;

/// <summary>Human friendly labels / formatting for the values coming from the wiki data layer.</summary>
public static class DisplayText
{
    public static string TierLabel(string? tier) => WikiText.TierLabel(tier);

    public static string TierClass(string? tier) => (tier ?? "").ToLowerInvariant() switch
    {
        "prehardmode" => "tier-pre",
        "hardmode" => "tier-hard",
        "postmoonlord" => "tier-post",
        "event" => "tier-event",
        _ => "tier-other"
    };

    public static string DifficultyLabel(GameDifficulty difficulty) => difficulty switch
    {
        GameDifficulty.Journey => "Viaje",
        GameDifficulty.Expert => "Experto",
        GameDifficulty.Master => "Maestro",
        _ => "Clásico"
    };

    public static string ShortDifficultyLabel(GameDifficulty difficulty) => difficulty switch
    {
        GameDifficulty.Journey => "Viaje",
        GameDifficulty.Expert => "Experto",
        GameDifficulty.Master => "Maestro",
        _ => "Clásico"
    };

    public static string RarityLabel(int? rarity) => rarity switch
    {
        null => "—",
        -1 => "Gris",
        0 => "Blanco",
        1 => "Azul",
        2 => "Verde",
        3 => "Naranja",
        4 => "Rojo claro",
        5 => "Rosa",
        6 => "Violeta claro",
        7 => "Lima",
        8 => "Amarillo",
        9 => "Cian",
        10 or 11 => "Rojo",
        _ => "Rareza " + rarity.Value.ToString(CultureInfo.InvariantCulture)
    };

    public static string RarityClass(int? rarity) => "rarity-" + (rarity switch
    {
        null => "none",
        -1 => "minus",
        0 => "zero",
        1 => "one",
        2 => "two",
        3 => "three",
        4 => "four",
        5 => "five",
        6 => "six",
        7 => "seven",
        8 => "eight",
        9 => "nine",
        10 => "ten",
        _ => "eleven"
    });

    /// <summary>2800 -> "2.800", keeps one decimal only when needed.</summary>
    public static string Number(double? value)
    {
        if (value is null) return "—";
        var v = value.Value;
        var formatted = Math.Abs(v % 1) < 0.05
            ? v.ToString("#,0", CultureInfo.GetCultureInfo("es-ES"))
            : v.ToString("#,0.#", CultureInfo.GetCultureInfo("es-ES"));
        return formatted;
    }

    public static string Number(int? value) => value is null ? "—" : Number((double)value.Value);

    public static string Percent(double ratio)
    {
        var pct = Math.Clamp(ratio, 0, 1) * 100;
        return pct.ToString("0", CultureInfo.GetCultureInfo("es-ES")) + "%";
    }

    public static string Relative(DateTime utc)
    {
        var delta = DateTime.UtcNow - utc;
        if (delta.TotalMinutes < 1) return "hace un momento";
        if (delta.TotalMinutes < 60) return $"hace {(int)delta.TotalMinutes} min";
        if (delta.TotalHours < 24) return $"hace {(int)delta.TotalHours} h";
        if (delta.TotalDays < 30) return $"hace {(int)delta.TotalDays} días";
        return utc.ToLocalTime().ToString("d MMM yyyy", CultureInfo.GetCultureInfo("es-ES"));
    }

    public static string Plural(int count, string singular, string plural) =>
        count == 1 ? $"1 {singular}" : $"{count} {plural}";
}
