using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Dtos;
using WikiTerra.Core.Primitives;

namespace WikiTerra.Data.Repositories;

public sealed class BossRepository(IDbContextFactory<WikiTerraDbContext> factory) : IBossRepository
{
    public async Task<IReadOnlyList<BossSummaryDto>> GetSummariesAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        return await db.Bosses
            .AsNoTracking()
            .OrderBy(b => b.SortOrder)
            .Select(b => new BossSummaryDto(
                b.Slug, b.Name, b.ImageFile, b.Tier, b.SortOrder, b.Environment,
                b.LifeClassic, b.LifeExpert, b.LifeMaster,
                b.DamageClassic, b.DamageExpert, b.DamageMaster))
            .ToListAsync(ct);
    }

    public async Task<BossSummaryDto?> GetSummaryAsync(string slug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug)) return null;
        await using var db = await factory.CreateDbContextAsync(ct);

        return await db.Bosses
            .AsNoTracking()
            .Where(b => b.Slug == slug)
            .Select(b => new BossSummaryDto(
                b.Slug, b.Name, b.ImageFile, b.Tier, b.SortOrder, b.Environment,
                b.LifeClassic, b.LifeExpert, b.LifeMaster,
                b.DamageClassic, b.DamageExpert, b.DamageMaster))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<BossDetailDto?> GetDetailAsync(string slug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug)) return null;
        await using var db = await factory.CreateDbContextAsync(ct);

        var boss = await db.Bosses
            .AsNoTracking()
            .Include(b => b.Sections)
            .Include(b => b.Tips)
            .Include(b => b.Trivia)
            .Include(b => b.Drops)
            .FirstOrDefaultAsync(b => b.Slug == slug, ct);

        if (boss is null) return null;

        return new BossDetailDto(
            boss.Id,
            boss.Slug,
            boss.Name,
            boss.NpcId,
            boss.ImageFile,
            boss.AnimatedImageFile,
            boss.Environment,
            boss.Ai,
            boss.Tier,
            boss.SortOrder,
            boss.LifeClassic,
            boss.LifeExpert,
            boss.LifeMaster,
            boss.DamageClassic,
            boss.DamageExpert,
            boss.DamageMaster,
            boss.Defense,
            boss.Knockback,
            boss.Money,
            SplitImmunities(boss.Immunities),
            boss.Summary,
            boss.Summoning,
            boss.Sections.OrderBy(s => s.SortOrder)
                .Select(s => new BossSectionDto(s.Heading, s.Level, s.Body, s.SortOrder)).ToList(),
            boss.Tips.OrderBy(t => t.SortOrder).Select(t => t.Text).ToList(),
            boss.Trivia.OrderBy(t => t.SortOrder).Select(t => t.Text).ToList(),
            boss.Drops.OrderBy(d => d.SortOrder)
                .Select(d => new BossDropDto(d.Name, d.ImageFile, d.Quantity, d.Rate, d.Mode, d.ItemId)).ToList());
    }

    public async Task<IReadOnlyList<string>> GetSlugsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        return await db.Bosses
            .AsNoTracking()
            .OrderBy(b => b.SortOrder)
            .Select(b => b.Slug)
            .ToListAsync(ct);
    }

    private static IReadOnlyList<string> SplitImmunities(string? raw)
        => string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
