using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Dtos;
using WikiTerra.Core.Entities;

namespace WikiTerra.Data.Services;

/// <summary>
/// Per-browser boss checklist. The token comes from a cookie, so every mutating call must be
/// idempotent: repeating the same call never duplicates an entry, and an unknown token simply
/// yields an empty board. A unique index on (board, bossSlug) is what makes the upsert safe.
/// </summary>
public sealed class ProgressService(IDbContextFactory<WikiTerraDbContext> factory) : IProgressService
{
    public async Task<ProgressBoardDto> GetOrCreateAsync(string token, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var board = await LoadBoardAsync(db, token, ct);

        return Map(board);
    }

    public async Task<ProgressBoardDto> SetBossAsync(
        string token, string bossSlug, bool defeated, int? deaths, string? notes, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var board = await LoadBoardAsync(db, token, ct, tracking: true);

        var entry = board.Entries.FirstOrDefault(e => e.BossSlug == bossSlug);
        if (entry is null)
        {
            entry = new ProgressEntry { BossSlug = bossSlug };
            board.Entries.Add(entry);
        }

        entry.Defeated = defeated;
        entry.Deaths = deaths;
        entry.Notes = notes;
        entry.UpdatedAtUtc = DateTime.UtcNow;
        board.UpdatedAtUtc = entry.UpdatedAtUtc;

        await db.SaveChangesAsync(ct);
        return Map(board);
    }

    public async Task<ProgressBoardDto> SetDeathsAsync(
        string token, string bossSlug, int deaths, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var board = await LoadBoardAsync(db, token, ct, tracking: true);

        var entry = board.Entries.FirstOrDefault(e => e.BossSlug == bossSlug);
        if (entry is null)
        {
            entry = new ProgressEntry { BossSlug = bossSlug };
            board.Entries.Add(entry);
        }

        entry.Deaths = Math.Max(0, deaths);
        entry.UpdatedAtUtc = DateTime.UtcNow;
        board.UpdatedAtUtc = entry.UpdatedAtUtc;

        await db.SaveChangesAsync(ct);
        return Map(board);
    }

    public async Task<ProgressBoardDto> MergeAsync(
        string sourceToken, string targetToken, CancellationToken ct = default)
    {
        var source = string.IsNullOrWhiteSpace(sourceToken) ? null : sourceToken.Trim();
        var target = string.IsNullOrWhiteSpace(targetToken) ? null : targetToken.Trim();

        if (target is null)
            return new ProgressBoardDto("", null, DateTime.UtcNow, []);

        await using var db = await factory.CreateDbContextAsync(ct);

        if (source is null || source == target)
            return Map(await LoadBoardAsync(db, target, ct, tracking: true));

        var boards = await db.ProgressBoards
            .Include(b => b.Entries)
            .Where(b => b.Token == source || b.Token == target)
            .ToListAsync(ct);

        var sourceBoard = boards.FirstOrDefault(b => b.Token == source);
        var targetBoard = boards.FirstOrDefault(b => b.Token == target);

        if (targetBoard is null)
        {
            targetBoard = new ProgressBoard
            {
                Token = target,
                UserId = UserIdFromToken(target),
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            db.ProgressBoards.Add(targetBoard);
        }
        else
        {
            targetBoard.UserId ??= UserIdFromToken(target);
        }

        if (sourceBoard is null)
        {
            targetBoard.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Map(targetBoard);
        }

        foreach (var entry in sourceBoard.Entries)
        {
            var existing = targetBoard.Entries.FirstOrDefault(e =>
                string.Equals(e.BossSlug, entry.BossSlug, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                targetBoard.Entries.Add(new ProgressEntry
                {
                    BossSlug = entry.BossSlug,
                    Defeated = entry.Defeated,
                    Deaths = entry.Deaths,
                    Notes = entry.Notes,
                    UpdatedAtUtc = entry.UpdatedAtUtc
                });
            }
            else
            {
                existing.Defeated |= entry.Defeated;
                existing.Deaths ??= entry.Deaths;
                existing.Notes ??= entry.Notes;
                existing.UpdatedAtUtc = DateTime.UtcNow;
            }
        }

        db.ProgressBoards.Remove(sourceBoard);
        targetBoard.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return Map(targetBoard);
    }

    public async Task<ProgressBoardDto> ResetAsync(string token, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var board = await LoadBoardAsync(db, token, ct, tracking: true);

        db.ProgressEntries.RemoveRange(board.Entries);
        board.Entries.Clear();
        board.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return Map(board);
    }

    public async Task<int> GetDefeatedCountAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return 0;
        await using var db = await factory.CreateDbContextAsync(ct);

        return await db.ProgressEntries
            .AsNoTracking()
            .CountAsync(e => e.Board.Token == token && e.Defeated, ct);
    }

    private static async Task<ProgressBoard> LoadBoardAsync(
        WikiTerraDbContext db, string token, CancellationToken ct, bool tracking = false)
    {
        var normalized = string.IsNullOrWhiteSpace(token) ? "anonymous" : token.Trim();

        var query = tracking
            ? db.ProgressBoards.Include(b => b.Entries)
            : db.ProgressBoards.AsNoTracking().Include(b => b.Entries);

        var board = await query.FirstOrDefaultAsync(b => b.Token == normalized, ct);
        if (board is not null)
        {
            if (tracking) board.UserId ??= UserIdFromToken(normalized);
            return board;
        }

        board = new ProgressBoard
        {
            Token = normalized,
            UserId = UserIdFromToken(normalized),
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

        if (!tracking)
        {
            // Persist it so the cookie's token is stable across requests.
            var tracked = new ProgressBoard
            {
                Token = normalized,
                UserId = UserIdFromToken(normalized),
                CreatedAtUtc = board.CreatedAtUtc,
                UpdatedAtUtc = board.UpdatedAtUtc
            };
            db.ProgressBoards.Add(tracked);
            await db.SaveChangesAsync(ct);
            return tracked;
        }

        db.ProgressBoards.Add(board);
        await db.SaveChangesAsync(ct);
        return board;
    }

    private static ProgressBoardDto Map(ProgressBoard board) => new(
        board.Token,
        board.DisplayName,
        board.UpdatedAtUtc,
        board.Entries
            .OrderBy(e => e.BossSlug)
            .Select(e => new ProgressEntryDto(e.BossSlug, e.Defeated, e.Deaths, e.Notes))
            .ToList());

    private static int? UserIdFromToken(string token) =>
        token.StartsWith("user:", StringComparison.Ordinal)
        && int.TryParse(token.AsSpan("user:".Length), out var id)
            ? id
            : null;
}
