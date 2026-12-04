using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Dtos;
using WikiTerra.Core.Primitives;
using WikiTerra.Core.Text;

namespace WikiTerra.Data.Services;

/// <summary>
/// Site-wide search over the denormalized <c>search_entries</c> table. Candidate narrowing uses
/// a LIKE prefilter in MySQL (indexed on Title); final ordering uses the pure
/// <see cref="SearchScorer"/> so ranking stays deterministic and unit-testable.
/// </summary>
public sealed class SearchService(IDbContextFactory<WikiTerraDbContext> factory) : ISearchService
{
    private const int MaxCandidates = 400;

    public async Task<IReadOnlyList<SearchHitDto>> SearchAsync(
        string query, SearchFilters? filters = null, int limit = 20, CancellationToken ct = default)
    {
        var terms = SearchScorer.Tokenize(query);
        if (terms.Count == 0) return [];

        limit = Math.Clamp(limit, 1, 100);
        await using var db = await factory.CreateDbContextAsync(ct);

        var entries = db.SearchEntries.AsNoTracking();

        if (filters?.Kind is { } kind)
            entries = entries.Where(e => e.Kind == kind);

        // Prefilter: at least one term must appear in title, keywords or body. Every term is
        // required by the scorer afterwards, so this only trims the candidate set. One query per
        // term: a multi-term `Any()` over columns translates to ROW(...) IN (...), which MariaDB
        // rejects. Ordering by title length keeps short, exact names ("Eye of Cthulhu") in the
        // candidate window instead of letting long item names crowd them out.
        var candidates = new Dictionary<(SearchEntityKind Kind, string Slug), Candidate>();
        foreach (var term in terms)
        {
            var rows = await entries
                .Where(e => e.Title.Contains(term) || e.Keywords.Contains(term) || e.Body.Contains(term))
                .OrderBy(e => e.Title.Length)
                .ThenBy(e => e.Title)
                .Take(MaxCandidates)
                .Select(e => new Candidate(e.Kind, e.Slug, e.Title, e.Subtitle, e.ImageFile, e.Body))
                .ToListAsync(ct);

            foreach (var row in rows) candidates.TryAdd((row.Kind, row.Slug), row);
        }

        var documents = candidates.Values
            .Select(c => new SearchDocument(c.Kind, c.Slug, c.Title, c.Subtitle, c.ImageFile, c.Body ?? ""));

        return SearchScorer.Rank(query, documents, filters, limit);
    }

    private sealed record Candidate(
        SearchEntityKind Kind, string Slug, string Title, string? Subtitle, string? ImageFile, string? Body);

    public async Task<IReadOnlyList<string>> SuggestAsync(string prefix, int limit = 8, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(prefix)) return [];

        limit = Math.Clamp(limit, 1, 25);
        var term = prefix.Trim();
        await using var db = await factory.CreateDbContextAsync(ct);

        // Prefix first, then anything containing it, deduplicated by title.
        var titles = await db.SearchEntries
            .AsNoTracking()
            .Where(e => e.Title.Contains(term))
            .Select(e => e.Title)
            .Distinct()
            .ToListAsync(ct);

        return titles
            .OrderByDescending(t => t.StartsWith(term, StringComparison.OrdinalIgnoreCase))
            .ThenBy(t => t.Length)
            .ThenBy(t => t, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();
    }
}
