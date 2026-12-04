using System.Text;
using System.Text.RegularExpressions;

namespace WikiTerra.Importer.Translation;

/// <summary>
/// Replaces known proper nouns (boss/item/enemy names) with placeholders before sending text to
/// the translation API, so names stay in their official English form. Aho-Corasick keeps this
/// fast for the ~7k names in the catalog.
/// </summary>
public sealed partial class ProperNameProtector
{
    private sealed class Node
    {
        public Dictionary<char, int> Next { get; } = [];
        public int Fail { get; set; }
        public List<int> Outputs { get; } = [];
    }

    private readonly List<Node> _nodes = [new()];
    private readonly List<string> _names = [];

    public ProperNameProtector(IEnumerable<string?> names)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in names)
        {
            var name = raw?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length < 3) continue;
            if (!seen.Add(name)) continue;

            Add(name.ToLowerInvariant(), _names.Count);
            _names.Add(name);
        }

        BuildFailures();
    }

    public int Count => _names.Count;

    public ProtectedText Protect(string text)
    {
        if (_names.Count == 0 || text.Length == 0)
            return new ProtectedText(text, []);

        var lower = new string(text.Select(char.ToLowerInvariant).ToArray());
        var matches = new List<Match>();
        var node = 0;

        for (var i = 0; i < lower.Length; i++)
        {
            var ch = lower[i];
            while (node != 0 && !_nodes[node].Next.ContainsKey(ch))
                node = _nodes[node].Fail;

            if (_nodes[node].Next.TryGetValue(ch, out var next))
                node = next;

            foreach (var id in _nodes[node].Outputs)
            {
                var start = i - _names[id].Length + 1;
                if (start < 0) continue;

                var end = i + 1;
                if (start > 0 && char.IsLetterOrDigit(lower[start - 1])) continue;
                if (end < lower.Length && char.IsLetterOrDigit(lower[end])) continue;

                matches.Add(new Match(start, end, id));
            }
        }

        if (matches.Count == 0)
            return new ProtectedText(text, []);

        matches.Sort((a, b) => a.Start != b.Start
            ? a.Start.CompareTo(b.Start)
            : b.End.CompareTo(a.End));

        var originals = new List<string>();
        var builder = new StringBuilder(text.Length + matches.Count * 6);
        var cursor = 0;

        foreach (var match in matches)
        {
            if (match.Start < cursor) continue;

            builder.Append(text, cursor, match.Start - cursor);
            var placeholder = originals.Count;
            originals.Add(text[match.Start..match.End]);
            builder.Append('\uE000').Append(placeholder).Append('\uE001');
            cursor = match.End;
        }

        builder.Append(text, cursor, text.Length - cursor);
        return new ProtectedText(builder.ToString(), originals);
    }

    public static string Restore(string text, IReadOnlyList<string> originals)
    {
        if (originals.Count == 0) return text;

        return PlaceholderRegex().Replace(text, match =>
        {
            var raw = match.Groups[1].Value;
            return int.TryParse(raw, out var id) && id >= 0 && id < originals.Count
                ? originals[id]
                : match.Value;
        });
    }

    private void Add(string pattern, int id)
    {
        var node = 0;
        foreach (var ch in pattern)
        {
            if (!_nodes[node].Next.TryGetValue(ch, out var next))
            {
                next = _nodes.Count;
                _nodes.Add(new Node());
                _nodes[node].Next[ch] = next;
            }

            node = next;
        }

        _nodes[node].Outputs.Add(id);
    }

    private void BuildFailures()
    {
        var queue = new Queue<int>();

        foreach (var next in _nodes[0].Next.Values)
        {
            _nodes[next].Fail = 0;
            queue.Enqueue(next);
        }

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            foreach (var (ch, next) in _nodes[current].Next)
            {
                var fail = _nodes[current].Fail;
                while (fail != 0 && !_nodes[fail].Next.ContainsKey(ch))
                    fail = _nodes[fail].Fail;

                if (_nodes[fail].Next.TryGetValue(ch, out var target) && target != next)
                    _nodes[next].Fail = target;

                _nodes[next].Outputs.AddRange(_nodes[_nodes[next].Fail].Outputs);
                queue.Enqueue(next);
            }
        }
    }

    private readonly record struct Match(int Start, int End, int Id);

    [GeneratedRegex("\uE000(\\d+)\uE001")]
    private static partial Regex PlaceholderRegex();
}

public sealed record ProtectedText(string Text, IReadOnlyList<string> Originals);
