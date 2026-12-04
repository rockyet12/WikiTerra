using System.Text;
using System.Text.RegularExpressions;
using WikiTerra.Core.Dtos;
using WikiTerra.Core.Primitives;

namespace WikiTerra.Core.Text;

/// <summary>One row ready to be indexed for site-wide search.</summary>
public sealed record SearchDocument(
    SearchEntityKind Kind,
    string Slug,
    string Title,
    string? Subtitle,
    string? ImageFile,
    string Body);

/// <summary>
/// Deterministic relevance scoring for the site search. Kept pure so it can be
/// unit tested independently of MySQL and reused for both live search and ranking.
/// </summary>
public static partial class SearchScorer
{
    private const double ExactTitleMatch = 100;
    private const double TitleStartsWith = 60;
    private const double TitleContains = 35;
    private const double WordInTitle = 18;
    private const double ExactAliasMatch = 25;
    private const double BodyContains = 8;

    public static IReadOnlyList<SearchHitDto> Rank(
        string query,
        IEnumerable<SearchDocument> documents,
        SearchFilters? filters = null,
        int limit = 20)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];

        var terms = Tokenize(query);
        if (terms.Count == 0) return [];

        var scored = new List<SearchHitDto>();
        foreach (var doc in documents)
        {
            if (filters?.Kind is { } kind && doc.Kind != kind) continue;

            var score = Score(terms, doc);
            if (score <= 0) continue;

            scored.Add(new SearchHitDto(doc.Kind, doc.Slug, doc.Title, doc.Subtitle, doc.ImageFile, score));
        }

        return scored
            .OrderByDescending(h => h.Score)
            .ThenBy(h => h.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(limit)
            .ToList();
    }

    public static double Score(IReadOnlyList<string> terms, SearchDocument doc)
    {
        if (terms.Count == 0) return 0;

        var title = Normalize(doc.Title);
        var subtitle = Normalize(doc.Subtitle);
        var body = Normalize(doc.Body);
        var slug = Normalize(doc.Slug.Replace('-', ' '));

        double score = 0;

        foreach (var term in terms)
        {
            var termScore = 0d;

            if (title == term) termScore += ExactTitleMatch;
            else if (title.StartsWith(term, StringComparison.Ordinal)) termScore += TitleStartsWith;
            else if (title.Contains(term, StringComparison.Ordinal)) termScore += TitleContains;
            else if (ContainsWholeWord(title, term)) termScore += WordInTitle;

            if (slug.Contains(term, StringComparison.Ordinal)) termScore += WordInTitle;
            if (subtitle.Contains(term, StringComparison.Ordinal)) termScore += ExactAliasMatch / 5;
            if (body.Contains(term, StringComparison.Ordinal)) termScore += BodyContains;

            if (termScore == 0) return 0; // every term must appear somewhere
            score += termScore;
        }

        // Whole-query bonus: "eye of cthulhu" should beat scattered single words.
        var fullQuery = string.Join(' ', terms);
        if (title.Contains(fullQuery, StringComparison.Ordinal)) score += ExactAliasMatch;

        return score;
    }

    /// <summary>Normalizes text for matching: lowercase, no accents, single spaces.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";

        var decomposed = value.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            var category = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        }

        return SpaceRegex().Replace(builder.ToString(), " ").Trim();
    }

    public static IReadOnlyList<string> Tokenize(string query)
        => Normalize(query)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct()
            .ToList();

    private static bool ContainsWholeWord(string haystack, string term)
    {
        var index = haystack.IndexOf(term, StringComparison.Ordinal);
        while (index >= 0)
        {
            var beforeOk = index == 0 || haystack[index - 1] == ' ';
            var afterIndex = index + term.Length;
            var afterOk = afterIndex >= haystack.Length || haystack[afterIndex] == ' ';
            if (beforeOk && afterOk) return true;
            index = haystack.IndexOf(term, index + 1, StringComparison.Ordinal);
        }

        return false;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
