using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WikiTerra.Importer.Translation;

/// <summary>
/// Google's Chrome dictionary endpoint, used by the importer. Requests are serialized, paced and
/// retried. Proper nouns are protected before translation and restored afterwards. If the
/// endpoint blocks the client several times in a row the run stops instead of hammering it.
/// </summary>
public sealed partial class TranslationClient(ProperNameProtector protector)
{
    private const string Endpoint =
        "https://clients5.google.com/translate_a/t?client=dict-chrome-ex&sl=en&tl=es";

    private const int ChunkSize = 2000;
    private const int MaxAttempts = 5;

    private static readonly HttpClient Http = CreateClient();
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(400);
    private static DateTime _lastRequestUtc = DateTime.MinValue;

    private readonly Dictionary<string, string> _protectedCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _plainCache = new(StringComparer.Ordinal);

    private int _consecutiveFailures;

    public int Requests { get; private set; }

    public bool Unavailable { get; private set; }

    public async Task<string> TranslateAsync(string? text, CancellationToken ct)
    {
        if (!NeedsTranslation(text)) return text ?? "";
        if (_protectedCache.TryGetValue(text!, out var cached)) return cached;

        var protectedText = protector.Protect(text!);
        if (!protectedText.Text.Any(char.IsLetter)) return text!;

        var parts = new List<string>();
        foreach (var chunk in Chunk(protectedText.Text, ChunkSize))
            parts.Add(await TranslateChunkAsync(chunk, ct));

        var translated = ProperNameProtector.Restore(
            CleanArticles(string.Concat(parts)), protectedText.Originals);

        _protectedCache[text!] = translated;
        return translated;
    }

    public async Task<string> TranslatePlainAsync(string? text, CancellationToken ct)
    {
        if (!NeedsTranslation(text)) return text ?? "";
        if (_plainCache.TryGetValue(text!, out var cached)) return cached;

        var parts = new List<string>();
        foreach (var chunk in Chunk(text!, ChunkSize))
            parts.Add(await TranslateChunkAsync(chunk, ct));

        var translated = string.Concat(parts);
        _plainCache[text!] = translated;
        return translated;
    }

    private async Task<string> TranslateChunkAsync(string chunk, CancellationToken ct)
    {
        if (Unavailable)
            throw new TranslationUnavailableException("El traductor está bloqueado.");

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            await Gate.WaitAsync(ct);
            try
            {
                await PaceAsync(ct);

                using var content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["q"] = chunk
                });

                using var response = await Http.PostAsync(Endpoint, content, ct);
                Requests++;

                if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                {
                    if (attempt < MaxAttempts)
                    {
                        await WaitBeforeRetryAsync(response, attempt, ct);
                        continue;
                    }

                    RegisterFailure();
                    throw new TranslationUnavailableException(
                        $"El traductor respondió HTTP {(int)response.StatusCode}.");
                }

                if (!response.IsSuccessStatusCode)
                {
                    RegisterFailure();
                    throw new TranslationUnavailableException(
                        $"El traductor respondió HTTP {(int)response.StatusCode}.");
                }

                var payload = await response.Content.ReadAsStringAsync(ct);
                var translated = Parse(payload);
                if (!string.IsNullOrWhiteSpace(translated))
                {
                    _consecutiveFailures = 0;
                    return translated;
                }

                RegisterFailure();
                throw new TranslationUnavailableException("El traductor devolvió una respuesta vacía.");
            }
            catch (Exception ex) when (
                (ex is HttpRequestException or TaskCanceledException or IOException) &&
                attempt < MaxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(15, Math.Pow(2, attempt))), ct);
            }
            finally
            {
                Gate.Release();
            }
        }

        RegisterFailure();
        throw new TranslationUnavailableException("El traductor no respondió tras varios intentos.");
    }

    private static async Task WaitBeforeRetryAsync(
        HttpResponseMessage response, int attempt, CancellationToken ct)
    {
        var retryAfter = response.Headers.RetryAfter?.Delta;
        var wait = retryAfter is { TotalSeconds: > 0 }
            ? retryAfter.Value
            : TimeSpan.FromSeconds(Math.Min(15, Math.Pow(2, attempt)));

        if (wait > TimeSpan.FromSeconds(15)) wait = TimeSpan.FromSeconds(15);
        await Task.Delay(wait, ct);
    }

    private static async Task PaceAsync(CancellationToken ct)
    {
        var since = DateTime.UtcNow - _lastRequestUtc;
        if (since < MinInterval)
            await Task.Delay(MinInterval - since, ct);

        _lastRequestUtc = DateTime.UtcNow;
    }

    private void RegisterFailure()
    {
        _consecutiveFailures++;
        if (_consecutiveFailures >= 3) Unavailable = true;
    }

    private static bool NeedsTranslation(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;

        var letters = 0;
        foreach (var ch in text)
            if (char.IsLetter(ch) && ++letters >= 2) return true;

        return false;
    }

    private static string CleanArticles(string text) =>
        ArticleRegex().Replace(text, "");

    private static string Parse(string payload)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;

        if (root.ValueKind == JsonValueKind.Array)
        {
            var builder = new StringBuilder();
            Append(root, builder);
            return builder.ToString();
        }

        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("sentences", out var sentences) &&
                sentences.ValueKind == JsonValueKind.Array)
            {
                var builder = new StringBuilder();
                foreach (var sentence in sentences.EnumerateArray())
                    if (sentence.TryGetProperty("trans", out var trans) &&
                        trans.ValueKind == JsonValueKind.String)
                        builder.Append(trans.GetString());

                return builder.ToString();
            }

            if (root.TryGetProperty("trans", out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString() ?? "";
        }

        return "";
    }

    private static void Append(JsonElement element, StringBuilder builder)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                builder.Append(element.GetString());
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    Append(item, builder);
                break;
        }
    }

    private static IEnumerable<string> Chunk(string text, int max)
    {
        var start = 0;

        while (start < text.Length)
        {
            if (text.Length - start <= max)
            {
                yield return text[start..];
                yield break;
            }

            var limit = start + max;
            var cut = FindCut(text, start, limit);
            if (cut <= start) cut = limit;

            var placeholderStart = text.LastIndexOf('\uE000', Math.Max(start, cut - 1), cut - start);
            if (placeholderStart >= start)
            {
                var placeholderEnd = text.IndexOf('\uE001', placeholderStart);
                if (placeholderEnd >= cut)
                    cut = placeholderStart > start ? placeholderStart : Math.Min(text.Length, placeholderEnd + 1);
            }

            if (cut <= start) cut = Math.Min(text.Length, start + max);

            yield return text[start..cut];
            start = cut;
        }
    }

    private static int FindCut(string text, int start, int limit)
    {
        var minimum = start + (limit - start) / 2;

        foreach (var separator in new[] { "\n\n", "\n", ". ", " " })
        {
            var index = text.LastIndexOf(separator, limit - 1, limit - start, StringComparison.Ordinal);
            if (index >= minimum) return index + separator.Length;
        }

        return limit;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120 Safari/537.36");
        return client;
    }

    [GeneratedRegex(@"\b(?:The|the)\s+(?=\uE000)", RegexOptions.CultureInvariant)]
    private static partial Regex ArticleRegex();
}

public sealed class TranslationUnavailableException(string message) : Exception(message);
