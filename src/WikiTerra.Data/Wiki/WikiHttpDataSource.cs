using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Text;

namespace WikiTerra.Data.Wiki;

/// <summary>
/// Talks to terraria.wiki.gg: Cargo export for structured NPC/item/drop rows and the
/// TextExtracts API for prose. Responses are third-party data, so every value is cleaned
/// through <see cref="WikiText"/> before it crosses this boundary.
/// </summary>
public sealed partial class WikiHttpDataSource(HttpClient http, ILogger<WikiHttpDataSource> logger) : IWikiDataSource
{
    public const string BaseUri = "https://terraria.wiki.gg";

    private const string NpcFields =
        "_pageName,name,image,type,environment,ai,damage,life,defense,knockback,money,npcid,immunities";

    private const string ItemFields =
        "_pageName,name,itemid,internalname,imagefile,type,damagetype,damage,defense,rare,stack,tooltip,buy,sell,usetime,hardmode";

    private const string DropFields = "_pageName,name,item,quantity,rate,expert,master,normal";

    /// <summary>
    /// The wiki is a small community host: it answers HTTP 429 under burst load and drops TCP
    /// connections when a client opens too many sockets. Every request is therefore serialized
    /// through this gate, spaced out, and retried with exponential backoff.
    /// </summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(350);
    private static DateTime _lastRequestUtc = DateTime.MinValue;

    private const int MaxAttempts = 5;

    /// <summary>
    /// Summonable bosses plus their parts. Pages whose rows are all tagged "boss Part"
    /// (Eater of Worlds, Golem, The Destroyer, Moon Lord) share one row set, so they only
    /// show up when the part tag is part of the filter.
    /// </summary>
    public Task<IReadOnlyList<RawNpc>> GetBossesRawAsync(CancellationToken ct = default)
        => GetNpcsAsync("type HOLDS \"Boss\" OR type HOLDS \"boss Part\"", 400, ct);

    public Task<IReadOnlyList<RawNpc>> GetEnemiesRawAsync(int limit, CancellationToken ct = default)
        => GetNpcsAsync(null, limit, ct);

    public async Task<IReadOnlyList<RawItem>> GetItemsRawAsync(int limit, CancellationToken ct = default)
    {
        var rows = await CargoAsync("Items", ItemFields, null, limit, ct);
        var items = new List<RawItem>(rows.Count);

        foreach (var row in rows)
        {
            var pageName = Text(row, "_pageName");
            var name = Text(row, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                logger.LogDebug("Item row sin nombre en {Page}", pageName);
                continue;
            }

            items.Add(new RawItem(
                pageName ?? "",
                name,
                Number(row, "itemid"),
                Text(row, "internalname"),
                Text(row, "imagefile"),
                Text(row, "type"),
                Text(row, "damagetype"),
                Text(row, "damage"),
                Text(row, "defense"),
                Text(row, "rare"),
                Text(row, "stack"),
                Text(row, "tooltip"),
                Text(row, "buy"),
                Text(row, "sell"),
                Text(row, "usetime"),
                Text(row, "hardmode")));
        }

        logger.LogInformation("Cargo Items: {Count} filas", items.Count);
        return items;
    }

    public async Task<IReadOnlyList<RawDrop>> GetDropsForAsync(string bossPageName, CancellationToken ct = default)
    {
        var rows = await CargoAsync("Drops", DropFields, $"_pageName=\"{bossPageName}\"", 200, ct);
        var drops = new List<RawDrop>(rows.Count);

        foreach (var row in rows)
        {
            var item = Text(row, "item");
            if (string.IsNullOrWhiteSpace(item)) continue;

            drops.Add(new RawDrop(
                Text(row, "_pageName") ?? bossPageName,
                item,
                null,
                Text(row, "quantity"),
                Text(row, "rate"),
                Flag(row, "expert"),
                Flag(row, "master"),
                null));
        }

        return drops;
    }

    public async Task<RawArticle> GetArticleAsync(string pageName, CancellationToken ct = default)
    {
        var url = $"{BaseUri}/api.php?action=query&prop=extracts&explaintext=1&format=json&formatversion=2&redirects=1" +
                  $"&titles={Uri.EscapeDataString(pageName)}";

        var payload = await GetStringAsync(url, $"Extract {pageName}", ct);
        if (payload is null) return new RawArticle(pageName, "", "", []);

        using var document = JsonDocument.Parse(payload);

        if (!document.RootElement.TryGetProperty("query", out var query) ||
            !query.TryGetProperty("pages", out var pages) || pages.GetArrayLength() == 0)
            return new RawArticle(pageName, "", "", []);

        var page = pages[0];
        if (page.TryGetProperty("missing", out _)) return new RawArticle(pageName, "", "", []);

        var plain = page.TryGetProperty("extract", out var extract) ? extract.GetString() ?? "" : "";
        var sections = SplitSections(plain);
        var intro = ExtractIntro(plain);

        return new RawArticle(pageName, intro, CleanArticleText(plain), sections);
    }

    /// <summary>Fetches the rendered first section, used to read the official infobox "Max Life" row.</summary>
    public async Task<string?> GetInfoboxHtmlAsync(string pageName, CancellationToken ct = default)
    {
        var url = $"{BaseUri}/api.php?action=parse&prop=text&section=0&format=json&formatversion=2" +
                  $"&page={Uri.EscapeDataString(pageName)}";

        var payload = await GetStringAsync(url, $"Infobox {pageName}", ct);
        if (payload is null) return null;

        using var document = JsonDocument.Parse(payload);
        if (document.RootElement.TryGetProperty("error", out _)) return null;
        return document.RootElement.TryGetProperty("parse", out var parse) &&
               parse.TryGetProperty("text", out var text)
            ? text.GetString()
            : null;
    }

    public async Task<byte[]?> GetImageAsync(string fileName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;

        // Direct /images/ path: zero redirects. Special:FilePath costs three redirects (four
        // TCP connections per image), which exhausts sockets against Cloudflare. It is only
        // used as a fallback for files the direct path cannot serve.
        var direct = await FetchImageAsync(ImagePath(fileName), fileName, ct);
        if (direct is not null) return direct;

        return await FetchImageAsync(
            $"{BaseUri}/wiki/Special:FilePath/{Uri.EscapeDataString(fileName)}", fileName, ct);
    }

    private static string ImagePath(string fileName)
        => $"{BaseUri}/images/{Uri.EscapeDataString(fileName.Replace(' ', '_'))}";

    private async Task<byte[]?> FetchImageAsync(string url, string fileName, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            await Gate.WaitAsync(ct);
            try
            {
                await PaceAsync(ct);

                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);

                if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                {
                    await BackoffAsync(response, attempt, fileName, ct);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    if (response.StatusCode != HttpStatusCode.NotFound)
                        logger.LogDebug("Imagen {File}: {Status}", fileName, (int)response.StatusCode);
                    return null;
                }

                var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
                if (!mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return null;

                var bytes = await response.Content.ReadAsByteArrayAsync(ct);
                return bytes.Length == 0 ? null : bytes;
            }
            catch (Exception ex) when (IsTransient(ex) && attempt < MaxAttempts)
            {
                logger.LogDebug("Imagen {File}: reintento {Attempt} ({Error})", fileName, attempt, ex.Message);
                await SleepAsync(attempt, ct);
            }
            catch (Exception ex) when (IsTransient(ex))
            {
                logger.LogWarning("Imagen {File}: se rindió tras {Attempts} intentos ({Error})",
                    fileName, MaxAttempts, ex.Message);
                return null;
            }
            finally
            {
                Gate.Release();
            }
        }

        return null;
    }

    /// <summary>Single entry point for every GET: paced, retried and backoff-aware.</summary>
    private async Task<string?> GetStringAsync(string url, string label, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            await Gate.WaitAsync(ct);
            try
            {
                await PaceAsync(ct);

                using var response = await http.GetAsync(url, ct);

                if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                {
                    await BackoffAsync(response, attempt, label, ct);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    logger.LogWarning("{Label}: HTTP {Status}", label, (int)response.StatusCode);
                    return null;
                }

                return await response.Content.ReadAsStringAsync(ct);
            }
            catch (Exception ex) when (IsTransient(ex) && attempt < MaxAttempts)
            {
                logger.LogDebug("{Label}: reintento {Attempt} ({Error})", label, attempt, ex.Message);
                await SleepAsync(attempt, ct);
            }
            catch (Exception ex) when (IsTransient(ex))
            {
                logger.LogWarning("{Label}: se rindió tras {Attempts} intentos ({Error})",
                    label, MaxAttempts, ex.Message);
                return null;
            }
            finally
            {
                Gate.Release();
            }
        }

        return null;
    }

    /// <summary>Keeps at least <see cref="MinInterval"/> between consecutive requests.</summary>
    private static async Task PaceAsync(CancellationToken ct)
    {
        var since = DateTime.UtcNow - _lastRequestUtc;
        if (since < MinInterval) await Task.Delay(MinInterval - since, ct);
        _lastRequestUtc = DateTime.UtcNow;
    }

    private async Task BackoffAsync(HttpResponseMessage response, int attempt, string label, CancellationToken ct)
    {
        if (attempt >= MaxAttempts)
        {
            logger.LogWarning("{Label}: sigue limitado (HTTP {Status}) tras {Attempts} intentos",
                label, (int)response.StatusCode, attempt);
            return;
        }

        var retryAfter = response.Headers.RetryAfter?.Delta;
        var wait = retryAfter is { TotalSeconds: > 0 } ? retryAfter.Value : TimeSpan.FromSeconds(2 * attempt);
        if (wait > TimeSpan.FromSeconds(30)) wait = TimeSpan.FromSeconds(30);

        logger.LogDebug("{Label}: limitado, esperando {Wait}s", label, (int)wait.TotalSeconds);
        await Task.Delay(wait, ct);
    }

    private static Task SleepAsync(int attempt, CancellationToken ct)
        => Task.Delay(TimeSpan.FromMilliseconds(400 * Math.Pow(2, attempt)), ct);

    /// <summary>Socket exhaustion, resets and timeouts are all worth retrying.</summary>
    private static bool IsTransient(Exception ex)
        => ex is HttpRequestException or TaskCanceledException or IOException;

    private async Task<IReadOnlyList<RawNpc>> GetNpcsAsync(string? where, int limit, CancellationToken ct)
    {
        var rows = await CargoAsync("NPCs", NpcFields, where, limit, ct);
        var npcs = new List<RawNpc>(rows.Count);

        foreach (var row in rows)
        {
            var pageName = Text(row, "_pageName");
            if (string.IsNullOrWhiteSpace(pageName)) continue;

            npcs.Add(new RawNpc(
                pageName,
                pageName,
                Number(row, "npcid"),
                List(row, "type"),
                Text(row, "image"),
                Text(row, "environment"),
                Text(row, "ai"),
                Text(row, "life"),
                Text(row, "damage"),
                Text(row, "defense"),
                Text(row, "knockback"),
                Text(row, "money"),
                List(row, "immunities")));
        }

        logger.LogInformation("Cargo NPCs ({Where}): {Count} filas", where ?? "all", npcs.Count);
        return npcs;
    }

    private async Task<List<Dictionary<string, JsonElement>>> CargoAsync(
        string table, string fields, string? where, int limit, CancellationToken ct)
    {
        var url = $"{BaseUri}/wiki/Special:CargoExport?tables={table}&fields={Uri.EscapeDataString(fields)}" +
                  $"&limit={limit}&format=json";
        if (!string.IsNullOrWhiteSpace(where)) url += "&where=" + Uri.EscapeDataString(where);

        var payload = await GetStringAsync(url, $"Cargo {table}", ct);
        if (payload is null) return [];

        if (!payload.TrimStart().StartsWith('['))
        {
            logger.LogWarning("Cargo {Table} devolvió un cuerpo no-JSON: {Head}", table,
                payload.Length > 200 ? payload[..200] : payload);
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(payload) ?? [];
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "No se pudo parsear el JSON de Cargo {Table}", table);
            return [];
        }
    }

    private static string? Text(Dictionary<string, JsonElement> row, string key)
    {
        if (!row.TryGetValue(key, out var value)) return null;

        var raw = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.ToString(),
            JsonValueKind.Array when value.GetArrayLength() > 0 => value[0].ValueKind == JsonValueKind.String
                ? value[0].GetString()
                : value[0].ToString(),
            _ => null
        };

        if (string.IsNullOrWhiteSpace(raw)) return null;
        var decoded = WikiText.Decode(raw);
        return string.IsNullOrWhiteSpace(decoded) ? null : decoded;
    }

    private static IReadOnlyList<string> List(Dictionary<string, JsonElement> row, string key)
    {
        if (!row.TryGetValue(key, out var value)) return [];

        if (value.ValueKind == JsonValueKind.Array)
        {
            return value.EnumerateArray()
                .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : item.ToString())
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => WikiText.Decode(item!))
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .ToList();
        }

        var single = Text(row, key);
        return string.IsNullOrWhiteSpace(single) ? [] : [single];
    }

    private static int? Number(Dictionary<string, JsonElement> row, string key)
    {
        if (!row.TryGetValue(key, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
        var text = Text(row, key);
        return int.TryParse(text, out var parsed) ? parsed : null;
    }

    private static bool Flag(Dictionary<string, JsonElement> row, string key)
    {
        if (!row.TryGetValue(key, out var value)) return false;
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt32(out var n) && n != 0,
            JsonValueKind.True => true,
            JsonValueKind.String => Text(row, key) is { } s && s != "0" && s != "None" &&
                                    !s.Equals("false", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static IReadOnlyList<ArticleSection> SplitSections(string plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText)) return [];

        var sections = new List<ArticleSection>();
        var matches = HeadingRegex().Matches(plainText);

        for (var i = 0; i < matches.Count; i++)
        {
            var match = matches[i];
            var level = match.Groups["marks"].Value.Length;
            var heading = match.Groups["title"].Value.Trim();
            var start = match.Index + match.Length;
            var end = i + 1 < matches.Count ? matches[i + 1].Index : plainText.Length;
            var body = CleanArticleText(plainText[start..end]);

            if (body.Length == 0) continue;
            sections.Add(new ArticleSection(heading, level, body));
        }

        return sections;
    }

    /// <summary>Everything before the first section heading, cleaned into a single paragraph block.</summary>
    private static string ExtractIntro(string plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText)) return "";

        var firstHeading = HeadingRegex().Match(plainText);
        var head = firstHeading.Success ? plainText[..firstHeading.Index] : plainText;
        return CleanArticleText(head);
    }

    /// <summary>Removes edit links, footnote markers and stray whitespace from an extract.</summary>
    private static string CleanArticleText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";

        var withoutFootnotes = FootnoteRegex().Replace(text, "");
        var withoutHeadings = HeadingRegex().Replace(withoutFootnotes, " ");
        var lines = withoutHeadings
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !line.Equals("Contents", StringComparison.OrdinalIgnoreCase));

        return string.Join("\n", lines).Trim();
    }

    [GeneratedRegex(@"^(?<marks>={2,6})\s*(?<title>[^\n=].*?)\s*\k<marks>\s*$",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"\[\d+\]", RegexOptions.CultureInvariant)]
    private static partial Regex FootnoteRegex();
}
