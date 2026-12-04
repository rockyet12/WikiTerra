namespace WikiTerra.Core.Domain;

/// <summary>Canonical vanilla boss progression used to sort checklists and timelines.</summary>
public static class Progression
{
    private static readonly string[] Ordered =
    [
        "king-slime",
        "eye-of-cthulhu",
        "eater-of-worlds",
        "brain-of-cthulhu",
        "queen-bee",
        "skeletron",
        "deerclops",
        "wall-of-flesh",
        "queen-slime",
        "the-twins",
        "the-destroyer",
        "skeletron-prime",
        "plantera",
        "golem",
        "duke-fishron",
        "empress-of-light",
        "lunatic-cultist",
        "moon-lord"
    ];

    /// <summary>Position in the vanilla progression, or int.MaxValue when not part of it.</summary>
    public static int IndexOf(string slug)
    {
        var i = Array.IndexOf(Ordered, slug);
        return i < 0 ? int.MaxValue : i;
    }

    public static IReadOnlyList<string> Slugs => Ordered;
}
