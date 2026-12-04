using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using WikiTerra.Core.Primitives;

namespace WikiTerra.Core.Text;

/// <summary>Helpers for turning messy wiki markup (HTML fragments, entities) into plain data.</summary>
public static partial class WikiText
{
    public static string Decode(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var decoded = WebUtility.HtmlDecode(value);
        return CollapseWhitespace(decoded).Trim();
    }

    public static string CollapseWhitespace(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return WhitespaceRegex().Replace(value, " ");
    }

    /// <summary>Strips every HTML tag and decodes entities.</summary>
    public static string StripHtml(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var withoutBreaks = value
            .Replace("<br/>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br />", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br>", "\n", StringComparison.OrdinalIgnoreCase);
        var stripped = TagRegex().Replace(withoutBreaks, " ");
        return Decode(stripped.Replace("\n", " "));
    }

    /// <summary>
    /// Parses a mode-aware wiki stat cell such as
    /// <c>2800/3640/4641</c> into its Classic/Expert/Master parts, or
    /// <c>12</c> into a single repeated value. The wiki also ships space-separated triples
    /// (<c>20 40 60 (contact)</c>), which collapse to their first three numbers.
    /// </summary>
    public static (double? Classic, double? Expert, double? Master) ParseModeStat(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return (null, null, null);

        var plain = StripHtml(html);
        if (plain.Length == 0) return (null, null, null);

        var segments = plain.Split(['/', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var numbers = Numbers(plain);

        // Three or more slash-separated cells keep one value each; anything else (a bare value or
        // a space-separated mode row) is read left to right.
        if (segments.Length >= 3)
        {
            var perSegment = segments
                .Select(ExtractNumber)
                .Where(n => n.HasValue)
                .Select(n => n!.Value)
                .ToList();
            if (perSegment.Count >= 3) numbers = perSegment.Cast<double?>().ToList();
        }

        var parts = numbers.Where(n => n is not null).Select(n => n!.Value).ToList();

        return parts.Count switch
        {
            0 => (null, null, null),
            1 => (parts[0], parts[0], parts[0]),
            2 => (parts[0], parts[1], parts[1]),
            _ => (parts[0], parts[1], parts[2])
        };
    }

    private static List<double?> Numbers(string plain)
        => NumberRegex().Matches(plain.Replace(",", ""))
            .Select(m => double.TryParse(m.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var d)
                ? (double?)d
                : null)
            .ToList();

    /// <summary>Extracts the first numeric token, tolerating thousands separators and unicode minus.</summary>
    public static double? ExtractNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Replace("−", "-").Replace("−", "-").Replace(",", "");
        var match = NumberRegex().Match(normalized);
        if (!match.Success) return null;

        if (double.TryParse(match.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var d))
            return d;
        return null;
    }

    /// <summary>Extracts a wiki image file name from an <c>[[File:Name.png|...]]</c> reference.</summary>
    public static string? ExtractImageFile(string? wikiMarkup)
    {
        if (string.IsNullOrWhiteSpace(wikiMarkup)) return null;
        var decoded = WebUtility.HtmlDecode(wikiMarkup);
        var match = FileRefRegex().Match(decoded);
        var name = match.Success ? match.Groups["file"].Value : decoded;
        name = name.Trim().Trim('[', ']');
        return name.Length == 0 ? null : name.Replace(' ', '_');
    }

    public static string Slugify(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";

        var normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) builder.Append(char.ToLowerInvariant(ch));
            else if (ch is ' ' or '-' or '_' or '\'' or '’' or '.' or '/') builder.Append('-');
        }

        var slug = SlugDashRegex().Replace(builder.ToString(), "-").Trim('-');
        return slug;
    }

    /// <summary>Spanish label for a stored content tier value.</summary>
    public static string TierLabel(string? tier) => tier switch
    {
        nameof(ContentTier.PreHardmode) => "Pre-Modo Difícil",
        nameof(ContentTier.Hardmode) => "Modo Difícil",
        nameof(ContentTier.PostMoonLord) => "Post-Moon Lord",
        nameof(ContentTier.Event) => "Evento",
        nameof(ContentTier.Other) => "Otros",
        _ => string.IsNullOrWhiteSpace(tier) ? "Sin clasificar" : tier!
    };

    /// <summary>Maps a wiki NPC/type list plus progress hints onto a content tier.</summary>
    public static string ClassifyTier(string? environment, string? summary, string? pageName)
    {
        var haystack = $"{environment} {summary} {pageName}".ToLowerInvariant();

        if (haystack.Contains("moon lord") || haystack.Contains("lunar events") ||
            haystack.Contains("celestial pillar") || haystack.Contains("martian madness"))
            return nameof(ContentTier.PostMoonLord);

        if (haystack.Contains("old one's army") || haystack.Contains("frost moon") ||
            haystack.Contains("pumpkin moon") || haystack.Contains("pirate invasion") ||
            haystack.Contains("solar eclipse") || haystack.Contains("goblin army") ||
            haystack.Contains("frost legion") || haystack.Contains("lantern night"))
            return nameof(ContentTier.Event);

        // "pre-Hardmode" must not be read as Hardmode: strip the negated form first.
        var hardmodeHaystack = haystack
            .Replace("pre-hardmode", " ")
            .Replace("pre hardmode", " ");

        if (hardmodeHaystack.Contains("hardmode") || hardmodeHaystack.Contains("hard mode"))
            return nameof(ContentTier.Hardmode);

        return nameof(ContentTier.PreHardmode);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"-?\d+(?:\.\d+)?")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\[\[\s*(?:File|Image)\s*:\s*(?<file>[^|\]]+?)\s*(?:\||\]\])", RegexOptions.IgnoreCase)]
    private static partial Regex FileRefRegex();

    [GeneratedRegex(@"-+")]
    private static partial Regex SlugDashRegex();
}
