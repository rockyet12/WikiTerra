using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Dtos;

namespace WikiTerra.Data.Repositories;

public sealed class EnemyRepository(IDbContextFactory<WikiTerraDbContext> factory) : IEnemyRepository
{
    public async Task<PagedResult<EnemyDto>> SearchAsync(
        string? query, string? environment, bool includeBosses, int page, int pageSize,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        await using var db = await factory.CreateDbContextAsync(ct);

        var enemies = db.Enemies.AsNoTracking();

        if (!includeBosses)
            enemies = enemies.Where(e => !e.IsBoss);

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            enemies = enemies.Where(e => e.Name.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(environment))
            enemies = enemies.Where(e => e.Environment == environment);

        var total = await enemies.CountAsync(ct);

        var rows = await enemies
            .OrderBy(e => e.Name)
            .ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new EnemyDto(
                e.Id, e.NpcId, e.Name, e.ImageFile, e.Types, e.Environment, e.Ai,
                e.Life, e.Damage, e.Defense, e.Money))
            .ToListAsync(ct);

        return new PagedResult<EnemyDto>(rows, total, page, pageSize);
    }

    public async Task<IReadOnlyList<string>> GetEnvironmentsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        return await db.Enemies
            .AsNoTracking()
            .Where(e => e.Environment != null && e.Environment != "")
            .Select(e => e.Environment!)
            .Distinct()
            .OrderBy(e => e)
            .ToListAsync(ct);
    }
}
