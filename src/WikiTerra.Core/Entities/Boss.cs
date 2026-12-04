using WikiTerra.Core.Primitives;

namespace WikiTerra.Core.Entities;

public sealed class Boss
{
    public int Id { get; set; }
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public int? NpcId { get; set; }
    public string? ImageFile { get; set; }
    public string? AnimatedImageFile { get; set; }
    public string? Environment { get; set; }
    public string? Ai { get; set; }
    public string Tier { get; set; } = "PreHardmode";
    public int SortOrder { get; set; }

    public double? LifeClassic { get; set; }
    public double? LifeExpert { get; set; }
    public double? LifeMaster { get; set; }
    public double? DamageClassic { get; set; }
    public double? DamageExpert { get; set; }
    public double? DamageMaster { get; set; }
    public double? Defense { get; set; }
    public string? Knockback { get; set; }
    public string? Money { get; set; }
    public string? Immunities { get; set; }

    /// <summary>Short intro paragraph, plain text.</summary>
    public string Summary { get; set; } = "";
    /// <summary>How to summon it, plain text.</summary>
    public string? Summoning { get; set; }

    /// <summary>True once the Spanish translation pass processed this row.</summary>
    public bool Translated { get; set; }

    /// <summary>True once the secondary labels (environment, AI, money, knockback) were translated.</summary>
    public bool TranslatedExtra { get; set; }

    public ICollection<BossSection> Sections { get; set; } = [];
    public ICollection<BossTip> Tips { get; set; } = [];
    public ICollection<BossTrivia> Trivia { get; set; } = [];
    public ICollection<BossDrop> Drops { get; set; } = [];
}

/// <summary>A named chunk of the wiki article (Behavior, Expert Mode, History...).</summary>
public sealed class BossSection
{
    public int Id { get; set; }
    public int BossId { get; set; }
    public Boss Boss { get; set; } = null!;
    public string Heading { get; set; } = "";
    public int Level { get; set; }
    public string Body { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Translated { get; set; }
    public bool TranslatedExtra { get; set; }
}

/// <summary>Actionable strategy advice ("how to beat it").</summary>
public sealed class BossTip
{
    public int Id { get; set; }
    public int BossId { get; set; }
    public Boss Boss { get; set; } = null!;
    public string Text { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Translated { get; set; }
}

public sealed class BossTrivia
{
    public int Id { get; set; }
    public int BossId { get; set; }
    public Boss Boss { get; set; } = null!;
    public string Text { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Translated { get; set; }
}

public sealed class BossDrop
{
    public int Id { get; set; }
    public int BossId { get; set; }
    public Boss Boss { get; set; } = null!;
    public int? ItemId { get; set; }
    public string Name { get; set; } = "";
    public string? ImageFile { get; set; }
    public string? Quantity { get; set; }
    public string? Rate { get; set; }
    public DropMode Mode { get; set; }
    public int SortOrder { get; set; }
    public bool Translated { get; set; }
}
