using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Dtos;

namespace WikiTerra.Data.Repositories;

public sealed class ItemRepository(IDbContextFactory<WikiTerraDbContext> factory) : IItemRepository
{
    public async Task<PagedResult<ItemDto>> SearchAsync(
        string? query, string? type, bool? hardmode, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        await using var db = await factory.CreateDbContextAsync(ct);

        var items = db.Items.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            items = items.Where(i => i.Name.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(type))
            items = items.Where(i => i.Type == type);

        if (hardmode is { } flag)
            items = items.Where(i => i.IsHardmode == flag);

        var total = await items.CountAsync(ct);

        var rows = await items
            .OrderBy(i => i.Name)
            .ThenBy(i => i.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(i => new ItemDto(
                i.Id, i.ItemId, i.Name, i.ImageFile, i.Type, i.Damage, i.Defense, i.Rarity,
                i.StackSize, i.Tooltip, i.BuyPrice, i.SellPrice, i.UseTime, i.IsHardmode))
            .ToListAsync(ct);

        return new PagedResult<ItemDto>(rows, total, page, pageSize);
    }

    public async Task<ItemDto?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        return await db.Items
            .AsNoTracking()
            .Where(i => i.Id == id)
            .Select(i => new ItemDto(
                i.Id, i.ItemId, i.Name, i.ImageFile, i.Type, i.Damage, i.Defense, i.Rarity,
                i.StackSize, i.Tooltip, i.BuyPrice, i.SellPrice, i.UseTime, i.IsHardmode))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<string>> GetTypesAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        return await db.Items
            .AsNoTracking()
            .Where(i => i.Type != null && i.Type != "")
            .Select(i => i.Type!)
            .Distinct()
            .OrderBy(t => t)
            .ToListAsync(ct);
    }
}
