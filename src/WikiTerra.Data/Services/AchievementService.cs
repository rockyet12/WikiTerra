using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Domain;
using WikiTerra.Core.Entities;

namespace WikiTerra.Data.Services;

public sealed class AchievementService(IDbContextFactory<WikiTerraDbContext> factory) : IAchievementService
{
    public async Task<RewardSummaryDto> EvaluateAsync(string token, CancellationToken ct = default)
    {
        var normalized = string.IsNullOrWhiteSpace(token) ? null : token.Trim();
        if (normalized is null) return Build([], null);

        await using var db = await factory.CreateDbContextAsync(ct);
        var board = await db.ProgressBoards
            .AsNoTracking()
            .Include(b => b.Entries)
            .FirstOrDefaultAsync(b => b.Token == normalized, ct);

        return board is null ? Build([], null) : Build(board.Entries, board.UpdatedAtUtc);
    }

    internal static RewardSummaryDto Build(
        IEnumerable<ProgressEntry> entries, DateTime? updatedAtUtc)
    {
        var defeated = entries
            .Where(e => e.Defeated)
            .GroupBy(e => e.BossSlug, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var defeatedCount = Progression.Slugs.Count(defeated.ContainsKey);
        var totalDeaths = Progression.Slugs
            .Where(defeated.ContainsKey)
            .Sum(slug => defeated[slug].Deaths ?? 0);

        var achievements = RewardCatalog.Definitions
            .Select(definition => Evaluate(definition, defeated, totalDeaths))
            .OrderBy(a => a.SortOrder)
            .ToList();

        var title = achievements
            .Where(a => a.Unlocked && a.TitleLabel is not null)
            .OrderByDescending(a => a.SortOrder)
            .Select(a => a.TitleLabel)
            .FirstOrDefault();

        var completed = defeatedCount >= Progression.Slugs.Count;

        return new RewardSummaryDto(
            defeatedCount,
            Progression.Slugs.Count,
            totalDeaths,
            completed,
            completed ? updatedAtUtc : null,
            title,
            achievements);
    }

    private static AchievementDto Evaluate(
        AchievementDefinition definition,
        IReadOnlyDictionary<string, ProgressEntry> defeated,
        int totalDeaths)
    {
        var progress = Math.Min(
            definition.Slugs.Count(defeated.ContainsKey),
            definition.Target);

        var unlocked = progress >= definition.Target
            && (!definition.RequiresNoDeaths || totalDeaths == 0);

        return new AchievementDto(
            definition.Key,
            definition.Title,
            definition.Description,
            definition.Icon,
            definition.TitleLabel,
            unlocked,
            progress,
            definition.Target,
            definition.SortOrder);
    }
}
