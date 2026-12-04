namespace WikiTerra.Core.Domain;

public sealed record AchievementDefinition(
    string Key,
    string Title,
    string Description,
    string Icon,
    string? TitleLabel,
    IReadOnlyList<string> Slugs,
    int Target,
    bool RequiresNoDeaths,
    int SortOrder);

public static class RewardCatalog
{
    private static readonly string[] PreHardmode = Progression.Slugs.Take(8).ToArray();
    private static readonly string[] Hardmode = Progression.Slugs.Skip(8).Take(9).ToArray();

    public static IReadOnlyList<AchievementDefinition> Definitions { get; } =
    [
        new(
            "first-blood",
            "Primera sangre",
            "Derrotá tu primer jefe.",
            "target",
            "Cazador de jefes",
            Progression.Slugs,
            1,
            false,
            10),
        new(
            "pre-hardmode",
            "Pre-Modo Difícil limpio",
            "Derrotá los 8 jefes iniciales.",
            "shield",
            "Veterano Pre-Modo Difícil",
            PreHardmode,
            8,
            false,
            20),
        new(
            "hardmode",
            "Modo Difícil roto",
            "Derrotá los 9 jefes del Modo Difícil.",
            "swords",
            "Rompe-Modo Difícil",
            Hardmode,
            9,
            false,
            30),
        new(
            "moon-lord",
            "Moon Lord caído",
            "Derrotá al jefe final.",
            "moon",
            "Asesino de Moon Lord",
            ["moon-lord"],
            1,
            false,
            40),
        new(
            "halfway",
            "Media conquista",
            "Derrotá 9 de los 18 jefes.",
            "trophy",
            null,
            Progression.Slugs,
            9,
            false,
            50),
        new(
            "completionist",
            "Maestro de Terraria",
            "Completá los 18 jefes.",
            "star",
            "Maestro de Terraria",
            Progression.Slugs,
            18,
            false,
            60),
        new(
            "flawless",
            "Sin una sola muerte",
            "Completá los 18 jefes sin registrar muertes.",
            "heart",
            "Leyenda sin muerte",
            Progression.Slugs,
            18,
            true,
            70)
    ];

    public static bool IsCanonical(string slug) => Progression.IndexOf(slug) != int.MaxValue;
}
