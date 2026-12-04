using WikiTerra.Core.Dtos;
using WikiTerra.Core.Primitives;

namespace WikiTerra.Core.Abstractions;

public interface IBossRepository
{
    Task<IReadOnlyList<BossSummaryDto>> GetSummariesAsync(CancellationToken ct = default);
    Task<BossSummaryDto?> GetSummaryAsync(string slug, CancellationToken ct = default);
    Task<BossDetailDto?> GetDetailAsync(string slug, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetSlugsAsync(CancellationToken ct = default);
}

public interface IItemRepository
{
    Task<PagedResult<ItemDto>> SearchAsync(
        string? query,
        string? type,
        bool? hardmode,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<ItemDto?> GetAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetTypesAsync(CancellationToken ct = default);
}

public interface IEnemyRepository
{
    Task<PagedResult<EnemyDto>> SearchAsync(
        string? query,
        string? environment,
        bool includeBosses,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<IReadOnlyList<string>> GetEnvironmentsAsync(CancellationToken ct = default);
}

public interface ISearchService
{
    Task<IReadOnlyList<SearchHitDto>> SearchAsync(
        string query,
        SearchFilters? filters = null,
        int limit = 20,
        CancellationToken ct = default);

    Task<IReadOnlyList<string>> SuggestAsync(string prefix, int limit = 8, CancellationToken ct = default);
}

public interface IProgressService
{
    Task<ProgressBoardDto> GetOrCreateAsync(string token, CancellationToken ct = default);
    Task<ProgressBoardDto> SetBossAsync(string token, string bossSlug, bool defeated, int? deaths, string? notes, CancellationToken ct = default);
    Task<ProgressBoardDto> SetDeathsAsync(string token, string bossSlug, int deaths, CancellationToken ct = default);
    Task<ProgressBoardDto> MergeAsync(string sourceToken, string targetToken, CancellationToken ct = default);
    Task<ProgressBoardDto> ResetAsync(string token, CancellationToken ct = default);
    Task<int> GetDefeatedCountAsync(string token, CancellationToken ct = default);
}

public interface IWikiDataSource
{
    Task<IReadOnlyList<RawNpc>> GetBossesRawAsync(CancellationToken ct = default);
    Task<IReadOnlyList<RawNpc>> GetEnemiesRawAsync(int limit, CancellationToken ct = default);
    Task<IReadOnlyList<RawItem>> GetItemsRawAsync(int limit, CancellationToken ct = default);
    Task<IReadOnlyList<RawDrop>> GetDropsForAsync(string bossPageName, CancellationToken ct = default);
    Task<RawArticle> GetArticleAsync(string pageName, CancellationToken ct = default);
    Task<string?> GetInfoboxHtmlAsync(string pageName, CancellationToken ct = default);
    Task<byte[]?> GetImageAsync(string fileName, CancellationToken ct = default);
}

public sealed record RawNpc(
    string PageName,
    string Name,
    int? NpcId,
    IReadOnlyList<string> Types,
    string? ImageFile,
    string? Environment,
    string? Ai,
    string? LifeHtml,
    string? DamageHtml,
    string? DefenseHtml,
    string? Knockback,
    string? Money,
    IReadOnlyList<string> Immunities);

public sealed record RawItem(
    string PageName,
    string Name,
    int? ItemId,
    string? InternalName,
    string? ImageFile,
    string? Type,
    string? DamageType,
    string? Damage,
    string? Defense,
    string? Rarity,
    string? Stack,
    string? Tooltip,
    string? Buy,
    string? Sell,
    string? UseTime,
    string? Hardmode);

public sealed record RawDrop(
    string BossPageName,
    string Name,
    int? ItemId,
    string? Quantity,
    string? Rate,
    bool Expert,
    bool Master,
    string? ImageFile);

public sealed record RawArticle(string PageName, string Intro, string PlainText, IReadOnlyList<ArticleSection> Sections);

public sealed record ArticleSection(string Heading, int Level, string Body);
