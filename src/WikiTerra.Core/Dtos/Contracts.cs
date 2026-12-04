using WikiTerra.Core.Primitives;

namespace WikiTerra.Core.Dtos;

public sealed record BossSummaryDto(
    string Slug,
    string Name,
    string? ImageFile,
    string Tier,
    int SortOrder,
    string? Environment,
    double? LifeClassic,
    double? LifeExpert,
    double? LifeMaster,
    double? DamageClassic,
    double? DamageExpert,
    double? DamageMaster)
{
    public double? LifeFor(GameDifficulty d) => d switch
    {
        GameDifficulty.Expert => LifeExpert,
        GameDifficulty.Master => LifeMaster,
        _ => LifeClassic
    };

    public double? DamageFor(GameDifficulty d) => d switch
    {
        GameDifficulty.Expert => DamageExpert,
        GameDifficulty.Master => DamageMaster,
        _ => DamageClassic
    };
}

public sealed record BossDetailDto(
    int Id,
    string Slug,
    string Name,
    int? NpcId,
    string? ImageFile,
    string? AnimatedImageFile,
    string? Environment,
    string? Ai,
    string Tier,
    int SortOrder,
    double? LifeClassic,
    double? LifeExpert,
    double? LifeMaster,
    double? DamageClassic,
    double? DamageExpert,
    double? DamageMaster,
    double? Defense,
    string? Knockback,
    string? Money,
    IReadOnlyList<string> Immunities,
    string Summary,
    string? Summoning,
    IReadOnlyList<BossSectionDto> Sections,
    IReadOnlyList<string> Tips,
    IReadOnlyList<string> Trivia,
    IReadOnlyList<BossDropDto> Drops);

public sealed record BossSectionDto(string Heading, int Level, string Body, int SortOrder);

public sealed record BossDropDto(
    string Name,
    string? ImageFile,
    string? Quantity,
    string? Rate,
    DropMode Mode,
    int? ItemId);

public sealed record ItemDto(
    int Id,
    int? ItemId,
    string Name,
    string? ImageFile,
    string? Type,
    int? Damage,
    int? Defense,
    int? Rarity,
    int? StackSize,
    string? Tooltip,
    string? BuyPrice,
    string? SellPrice,
    int? UseTime,
    bool IsHardmode);

public sealed record EnemyDto(
    int Id,
    int? NpcId,
    string Name,
    string? ImageFile,
    string? Types,
    string? Environment,
    string? Ai,
    double? Life,
    double? Damage,
    double? Defense,
    string? Money);

public sealed record SearchHitDto(
    SearchEntityKind Kind,
    string Slug,
    string Title,
    string? Subtitle,
    string? ImageFile,
    double Score);

public sealed record SearchFilters(
    SearchEntityKind? Kind = null,
    string? Tier = null,
    string? Environment = null,
    bool? Hardmode = null);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;
}

public sealed record ProgressEntryDto(string BossSlug, bool Defeated, int? Deaths, string? Notes);

public sealed record ProgressBoardDto(
    string Token,
    string? DisplayName,
    DateTime UpdatedAtUtc,
    IReadOnlyList<ProgressEntryDto> Entries);

public sealed record ImportReportDto(
    int Bosses,
    int Items,
    int Enemies,
    int SearchEntries,
    int Images,
    IReadOnlyList<string> Warnings);
