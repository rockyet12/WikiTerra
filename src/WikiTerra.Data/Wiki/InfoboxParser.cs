using System.Text.RegularExpressions;
using WikiTerra.Core.Text;

namespace WikiTerra.Data.Wiki;

/// <summary>
/// Reads the rendered infobox rows ("Max Life", "Damage", "Defense", ...) from the wiki's
/// section 0 HTML. Multi-part bosses (Moon Lord, Golem, Destroyer) report per-part numbers in
/// Cargo, so the authoritative total lives only in this rendered row.
/// </summary>
public static partial class InfoboxParser
{
    public static InfoboxStats Parse(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return new InfoboxStats();

        string? life = null, damage = null, defense = null, knockback = null, money = null;

        foreach (Match row in RowRegex().Matches(html))
        {
            var text = WikiText.CollapseWhitespace(WikiText.StripHtml(ToPlainRow(row.Groups["cells"].Value)));
            if (text.Length == 0) continue;

            if (life is null && TryValue(text, "Max Life", out var lifeText)) life = lifeText;
            else if (damage is null && TryValue(text, "Damage", out var damageText)) damage = damageText;
            else if (defense is null && TryValue(text, "Defense", out var defenseText)) defense = defenseText;
            else if (knockback is null && TryValue(text, "KB Resist", out var kbText)) knockback = kbText;
            else if (money is null && TryValue(text, "Coins", out var moneyText)) money = moneyText;
        }

        return new InfoboxStats
        {
            LifeRow = life,
            DamageRow = damage,
            DefenseRow = defense,
            KnockbackRow = knockback,
            MoneyRow = money
        };
    }

    /// <summary>Cleans the row so labels and values stay separated by a single space.</summary>
    private static string ToPlainRow(string cells)
        => cells
            .Replace("</td>", " | ", StringComparison.OrdinalIgnoreCase)
            .Replace("</th>", " | ", StringComparison.OrdinalIgnoreCase);

    private static bool TryValue(string row, string label, out string value)
    {
        value = "";

        var index = row.IndexOf(label, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return false;

        var tail = row[(index + label.Length)..].TrimStart(' ', '|', ':');
        if (tail.Length == 0) return false;

        // A value row is short; the sounds/notes rows are long prose.
        value = tail.Length > 160 ? tail[..160] : tail;
        return true;
    }

    [GeneratedRegex(@"<tr[^>]*>(?<cells>.*?)</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RowRegex();
}

public sealed partial class InfoboxStats
{
    public string? LifeRow { get; init; }
    public string? DamageRow { get; init; }
    public string? DefenseRow { get; init; }
    public string? KnockbackRow { get; init; }
    public string? MoneyRow { get; init; }

    /// <summary>Parses the "(total)" form of a multi-part boss life row, if present.</summary>
    public (double? Classic, double? Expert, double? Master) Life()
    {
        if (string.IsNullOrWhiteSpace(LifeRow)) return (null, null, null);

        // "145000 217500 277311 (total)" and "60000 / 90000 / 114749 (total)" both collapse to
        // the first three numbers of the total segment.
        var totalIndex = LifeRow.IndexOf("(total)", StringComparison.OrdinalIgnoreCase);
        var scope = totalIndex >= 0
            ? LifeRow[..totalIndex]
            : LifeRow;

        var numbers = NumberRegex().Matches(scope)
            .Select(m => double.TryParse(m.Value, out var d) ? (double?)d : null)
            .Where(d => d is not null)
            .Select(d => d!.Value)
            .ToList();

        // Multi-part rows list parts after the total: keep only the leading triple.
        if (numbers.Count > 3 && !scope.Contains("(total)", StringComparison.OrdinalIgnoreCase))
            numbers = numbers.Take(3).ToList();

        return numbers.Count switch
        {
            0 => (null, null, null),
            1 => (numbers[0], null, null),
            2 => (numbers[0], numbers[1], null),
            _ => (numbers[0], numbers[1], numbers[2])
        };
    }

    [GeneratedRegex(@"\d[\d,]*(?:\.\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRegex();
}
