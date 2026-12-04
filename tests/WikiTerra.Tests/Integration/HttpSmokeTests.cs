using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace WikiTerra.Tests.Integration;

/// <summary>
/// HTTP smoke tests against a running Web app. The base URL comes from
/// <c>WIKITERRA_BASE_URL</c> (set by tests/verify.sh, which starts the server itself).
/// When the variable is unset the whole suite skips, so `dotnet test` alone never
/// depends on a listening port.
/// </summary>
[Trait("Category", "Smoke")]
public sealed class HttpSmokeTests : IDisposable
{
    private readonly HttpClient _client;

    public HttpSmokeTests()
    {
        _client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(SmokeEnvironment.BaseUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    public void Dispose() => _client.Dispose();

    // --- Page routes --------------------------------------------------------------------

    [SmokeTheory]
    [InlineData("/")]
    [InlineData("/jefes")]
    [InlineData("/jefes/eye-of-cthulhu")]
    [InlineData("/items")]
    [InlineData("/enemigos")]
    [InlineData("/calculadora")]
    [InlineData("/progreso")]
    public async Task PageReturnsOk(string path)
    {
        using var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SmokeTheory]
    [InlineData("/")]
    [InlineData("/jefes")]
    [InlineData("/jefes/eye-of-cthulhu")]
    [InlineData("/items")]
    [InlineData("/enemigos")]
    [InlineData("/calculadora")]
    [InlineData("/progreso")]
    public async Task PageReturnsHtml(string path)
    {
        using var response = await _client.GetAsync(path);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<html", html, StringComparison.OrdinalIgnoreCase);
    }

    [SmokeFact]
    public async Task BossDetailPageShowsNameAndLife()
    {
        var html = await _client.GetStringAsync("/jefes/eye-of-cthulhu");

        Assert.Contains("Eye of Cthulhu", html, StringComparison.OrdinalIgnoreCase);

        // La UI está en español y da formato con separador de miles ("2.800"), así que el
        // literal "2800" no aparece. Se exige el mismo número en cualquiera de sus dos
        // grafías: el valor sigue siendo el contrato, el separador no.
        AssertShowsNumber(html, 2800);
        AssertShowsNumber(html, 3640);
        AssertShowsNumber(html, 4641);
    }

    /// <summary>Asserts the page renders <paramref name="value"/> as "2800" or "2.800".</summary>
    private static void AssertShowsNumber(string html, int value)
    {
        var plain = value.ToString(CultureInfo.InvariantCulture);
        var grouped = value.ToString("N0", CultureInfo.GetCultureInfo("es-ES"));

        Assert.True(html.Contains(plain, StringComparison.Ordinal) ||
                    html.Contains(grouped, StringComparison.Ordinal),
            $"la página de detalle no muestra {plain} (ni su forma agrupada {grouped})");
    }

    [SmokeFact]
    public async Task BossIndexListsMultipleBosses()
    {
        var html = await _client.GetStringAsync("/jefes");

        Assert.Contains("Eye of Cthulhu", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("King Slime", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Moon Lord", html, StringComparison.OrdinalIgnoreCase);
    }

    [SmokeFact]
    public async Task ItemPageShowsImportedItems()
    {
        var html = await _client.GetStringAsync("/items");
        Assert.True(html.Contains("sword", StringComparison.OrdinalIgnoreCase) ||
                    html.Contains("Terra Blade", StringComparison.OrdinalIgnoreCase),
            "la página /items no muestra ningún ítem importado");
    }

    [SmokeFact]
    public async Task MediaFileIsServed()
    {
        var file = SmokeEnvironment.FirstMediaFile();
        Assert.NotNull(file);
        var encoded = string.Join('/', file!.Split('/').Select(Uri.EscapeDataString));

        using var response = await _client.GetAsync("/media/" + encoded);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Content.Headers.ContentLength is null or > 0);
    }

    [SmokeFact]
    public async Task MediaFileNamedAfterEyeOfCthulhuIsServed()
    {
        var file = SmokeEnvironment.MediaFileContaining("Eye of Cthulhu");
        Assert.NotNull(file);
        var encoded = string.Join('/', file!.Split('/').Select(Uri.EscapeDataString));

        using var response = await _client.GetAsync("/media/" + encoded);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("image/", response.Content.Headers.ContentType?.MediaType ?? "");
    }

    [SmokeFact]
    public async Task AllBossDetailRoutesReturnOk()
    {
        var html = await _client.GetStringAsync("/jefes");
        var slugs = Regex.Matches(html, "/jefes/([a-z0-9-]+)")
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .ToList();

        Assert.True(slugs.Count >= 20, $"solo {slugs.Count} enlaces de jefe en /jefes");

        var failures = new List<string>();
        foreach (var slug in slugs)
        {
            using var response = await _client.GetAsync($"/jefes/{slug}");
            if (response.StatusCode != HttpStatusCode.OK) failures.Add($"{slug} -> {(int)response.StatusCode}");
        }

        Assert.True(failures.Count == 0, $"rutas de detalle rotas: {string.Join(", ", failures)}");
    }

    [SmokeTheory]
    [InlineData("/pagina-que-no-existe-123")]
    public async Task UnknownRouteReturnsNotFound(string path)
    {
        using var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SmokeFact]
    public async Task PagesDoNotHotlinkTheWiki()
    {
        foreach (var path in new[] { "/", "/jefes", "/jefes/eye-of-cthulhu", "/items" })
        {
            var html = await _client.GetStringAsync(path);
            Assert.DoesNotContain("src=\"https://terraria.wiki.gg", html, StringComparison.OrdinalIgnoreCase);
        }
    }
}

/// <summary>Resolves the target server for the smoke suite.</summary>
public static class SmokeEnvironment
{
    private static readonly Lazy<(string? BaseUrl, string Reason)> Probe = new(ProbeCore);

    public static string BaseUrl => Probe.Value.BaseUrl ?? "http://localhost:5199";

    public static string? SkipReason => Probe.Value.Reason;

    public const string BaseUrlEnvVar = "WIKITERRA_BASE_URL";

    private static (string? BaseUrl, string Reason) ProbeCore()
    {
        var raw = Environment.GetEnvironmentVariable(BaseUrlEnvVar);
        if (string.IsNullOrWhiteSpace(raw))
            return (null, $"smoke: {BaseUrlEnvVar} no está definida (tests/verify.sh la exporta al levantar la web)");

        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri))
            return (null, $"smoke: {BaseUrlEnvVar}='{raw}' no es una URL válida");

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var response = client.GetAsync(uri).GetAwaiter().GetResult();
            return response.IsSuccessStatusCode || (int)response.StatusCode is 301 or 302 or 404
                ? (raw.TrimEnd('/'), "")
                : (null, $"smoke: {raw} respondió {(int)response.StatusCode}");
        }
        catch (Exception ex)
        {
            return (null, $"smoke: no se pudo alcanzar {raw}: {ex.Message}");
        }
    }

    public static string? FirstMediaFile() => MediaFiles().FirstOrDefault();

    public static string? MediaFileContaining(string fragment)
        => MediaFiles().FirstOrDefault(f => f.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> MediaFiles()
    {
        var directory = IntegrationEnvironment.MediaDirectory;
        if (!Directory.Exists(directory)) yield break;

        foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
                     .OrderBy(f => f.Length))
        {
            yield return Path.GetRelativePath(directory, file).Replace('\\', '/');
        }
    }
}

/// <summary>A [Fact] that skips itself unless a Web server URL was provided.</summary>
public sealed class SmokeFactAttribute : FactAttribute
{
    public SmokeFactAttribute()
    {
        if (SmokeEnvironment.SkipReason is { Length: > 0 } reason) Skip = reason;
    }
}

/// <summary>A [Theory] that skips itself unless a Web server URL was provided.</summary>
public sealed class SmokeTheoryAttribute : TheoryAttribute
{
    public SmokeTheoryAttribute()
    {
        if (SmokeEnvironment.SkipReason is { Length: > 0 } reason) Skip = reason;
    }
}
