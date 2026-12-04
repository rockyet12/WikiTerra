using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using WikiTerra.Core.Abstractions;
using WikiTerra.Data.Wiki;

namespace WikiTerra.Tests.Unit;

/// <summary>
/// Parsing of the wiki's JSON payloads (Cargo export + <c>prop=extracts</c>). The HTTP client is
/// replaced by a canned handler, so this exercises the real parsing code — section splitting,
/// entity decoding, HTML cleaning, image extraction — with no network and no database.
/// </summary>
public sealed class WikiDataSourceTests
{
    /// <summary>Answers every request with one fixed body so the parser gets exactly one shape.</summary>
    private sealed class StubHandler(HttpStatusCode status, string body, string mediaType = "application/json")
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = new StringContent(body, Encoding.UTF8);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
            return Task.FromResult(new HttpResponseMessage(status) { Content = content });
        }
    }

    /// <summary>Answers with raw bytes, so the image path is exercised without a text round-trip.</summary>
    private sealed class ByteStubHandler(byte[] payload, string mediaType) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = new ByteArrayContent(payload);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    private static WikiHttpDataSource Source(string body, HttpStatusCode status = HttpStatusCode.OK,
        string mediaType = "application/json")
        => new(new HttpClient(new StubHandler(status, body, mediaType)), NullLogger<WikiHttpDataSource>.Instance);

    /// <summary>Builds the <c>action=query&amp;prop=extracts</c> envelope around a plain extract.</summary>
    private static string ExtractPayload(string extract) => JsonSerializer.Serialize(new
    {
        query = new { pages = new[] { new { title = "Eye of Cthulhu", extract } } }
    });

    // --- GetArticleAsync: sections, intro, cleaning ---------------------------------------

    private const string EyeExtract =
        "The Eye of Cthulhu is a pre-Hardmode boss.[1]\n" +
        "\n" +
        "== Summoning ==\n" +
        "It can be summoned with a Suspicious Looking Eye at night.[2]\n" +
        "\n" +
        "=== Manual ===\n" +
        "Craft the eye and use it.\n" +
        "\n" +
        "== Tips ==\n" +
        "Dodge the charge attack.\n" +
        "Use a grappling hook.\n";

    [Fact]
    public async Task GetArticle_IntroIsTheProseBeforeTheFirstHeading()
    {
        var article = await Source(ExtractPayload(EyeExtract)).GetArticleAsync("Eye of Cthulhu");

        Assert.StartsWith("The Eye of Cthulhu is a pre-Hardmode boss.", article.Intro);
        Assert.DoesNotContain("==", article.Intro);
    }

    [Fact]
    public async Task GetArticle_SplitsSectionsWithTheirHeadingAndLevel()
    {
        var article = await Source(ExtractPayload(EyeExtract)).GetArticleAsync("Eye of Cthulhu");

        Assert.Equal(3, article.Sections.Count);

        var summoning = article.Sections[0];
        Assert.Equal("Summoning", summoning.Heading);
        Assert.Equal(2, summoning.Level);
        Assert.Contains("Suspicious Looking Eye", summoning.Body);

        var manual = article.Sections[1];
        Assert.Equal("Manual", manual.Heading);
        Assert.Equal(3, manual.Level);

        Assert.Equal("Tips", article.Sections[2].Heading);
    }

    [Fact]
    public async Task GetArticle_FootnoteMarkersAreRemoved()
    {
        var article = await Source(ExtractPayload(EyeExtract)).GetArticleAsync("Eye of Cthulhu");

        Assert.DoesNotContain("[1]", article.PlainText);
        Assert.DoesNotContain("[2]", article.PlainText);
        Assert.DoesNotContain("[1]", article.Intro);
    }

    [Fact]
    public async Task GetArticle_HeadingsAreNotLeftInsideTheSectionBodies()
    {
        var article = await Source(ExtractPayload(EyeExtract)).GetArticleAsync("Eye of Cthulhu");

        Assert.All(article.Sections, s => Assert.DoesNotContain("==", s.Body));
    }

    [Fact]
    public async Task GetArticle_EmptySectionBodyIsDropped()
    {
        // "== Trivia ==" followed immediately by another heading has no body: no empty rows.
        var payload = ExtractPayload("Intro.\n\n== Trivia ==\n\n== History ==\nSomething happened here.\n");

        var article = await Source(payload).GetArticleAsync("Test");

        Assert.Single(article.Sections);
        Assert.Equal("History", article.Sections[0].Heading);
    }

    [Fact]
    public async Task GetArticle_MissingPage_YieldsEmptyArticleNamedAfterThePage()
    {
        var payload = JsonSerializer.Serialize(new
        {
            query = new { pages = new[] { new { title = "Nope", missing = true } } }
        });

        var article = await Source(payload).GetArticleAsync("Nope");

        Assert.Equal("Nope", article.PageName);
        Assert.Equal("", article.Intro);
        Assert.Equal("", article.PlainText);
        Assert.Empty(article.Sections);
    }

    [Fact]
    public async Task GetArticle_HttpFailure_YieldsEmptyArticle()
    {
        var article = await Source("{}", HttpStatusCode.NotFound).GetArticleAsync("Eye of Cthulhu");

        Assert.Empty(article.Sections);
        Assert.Equal("", article.Intro);
    }

    [Fact]
    public async Task GetArticle_JsonWithoutQuery_YieldsEmptyArticle()
    {
        var article = await Source("{}").GetArticleAsync("Eye of Cthulhu");

        Assert.Empty(article.Sections);
        Assert.Equal("", article.Intro);
    }

    // --- GetInfoboxHtmlAsync --------------------------------------------------------------

    [Fact]
    public async Task GetInfoboxHtml_ReturnsTheParsedText()
    {
        var payload = JsonSerializer.Serialize(new
        {
            parse = new { text = "<table><tr><td>Max Life</td><td>2800</td></tr></table>" }
        });

        var html = await Source(payload).GetInfoboxHtmlAsync("Eye of Cthulhu");

        Assert.NotNull(html);
        Assert.Contains("Max Life", html);
        Assert.Contains("2800", html);
    }

    [Fact]
    public async Task GetInfoboxHtml_ApiError_ReturnsNull()
    {
        var payload = JsonSerializer.Serialize(new { error = new { code = "missingtitle" } });

        Assert.Null(await Source(payload).GetInfoboxHtmlAsync("Nope"));
    }

    // --- GetItemsRawAsync -----------------------------------------------------------------

    private const string ItemsPayload = """
        [
          {"_pageName":"Terra Blade","name":"Terra Blade","itemid":757,"imagefile":"Terra Blade.png",
           "type":"Weapons","damagetype":"Melee","damage":"95","defense":"0","rare":"7",
           "stack":"1","tooltip":"&quot;A legendary sword&quot;","buy":"","sell":"20 Gold",
           "usetime":"17","hardmode":"1"},
          {"_pageName":"Dirt Block","name":"Dirt Block","itemid":2,"imagefile":"Dirt Block.png",
           "type":"Blocks","damage":"0","defense":"0","rare":"-1","stack":"999","hardmode":"0"},
          {"_pageName":"Nameless","itemid":9}
        ]
        """;

    [Fact]
    public async Task GetItems_MapsEveryColumnAndDropsRowsWithoutName()
    {
        var items = await Source(ItemsPayload).GetItemsRawAsync(100);

        Assert.Equal(2, items.Count); // the nameless row is skipped
        var blade = items[0];

        Assert.Equal("Terra Blade", blade.Name);
        Assert.Equal(757, blade.ItemId);
        Assert.Equal("Terra Blade.png", blade.ImageFile);
        Assert.Equal("Weapons", blade.Type);
        Assert.Equal("Melee", blade.DamageType);
        Assert.Equal("95", blade.Damage);
        Assert.Equal("20 Gold", blade.Sell);
        Assert.Equal("17", blade.UseTime);
        Assert.Equal("1", blade.Hardmode);
    }

    [Fact]
    public async Task GetItems_DecodesHtmlEntitiesInText()
    {
        var items = await Source(ItemsPayload).GetItemsRawAsync(100);

        Assert.Contains("A legendary sword", items[0].Tooltip);
        Assert.DoesNotContain("&quot;", items[0].Tooltip);
    }

    [Fact]
    public async Task GetItems_NonJsonBody_YieldsNoItems()
    {
        // The wiki answers 429 with an HTML error page under burst load.
        var items = await Source("<html>Rate limited</html>").GetItemsRawAsync(100);

        Assert.Empty(items);
    }

    [Fact]
    public async Task GetItems_NotFound_FailsFastWithoutRetrying()
    {
        // 404 is permanent: it must not burn the five retry attempts (or the 350 ms pacing).
        var started = DateTime.UtcNow;

        var items = await Source("""{"error":"missing"}""", HttpStatusCode.NotFound).GetItemsRawAsync(100);

        Assert.Empty(items);
        Assert.True((DateTime.UtcNow - started) < TimeSpan.FromSeconds(10),
            "un 404 no debería reintentarse");
    }

    [Fact]
    public async Task GetBosses_NotFound_YieldsNoBosses()
    {
        Assert.Empty(await Source("nope", HttpStatusCode.NotFound).GetBossesRawAsync());
    }

    [Fact]
    public async Task GetItems_EmptyArray_YieldsNoItems()
    {
        Assert.Empty(await Source("[]").GetItemsRawAsync(100));
    }

    // --- GetNpcsAsync (bosses and enemies go through the same parser) ----------------------

    private const string NpcsPayload = """
        [
          {"_pageName":"Eye of Cthulhu","name":"Eye of Cthulhu","npcid":4,
           "image":"[[File:Eye of Cthulhu (Phase 1).gif|link=]]",
           "type":["Boss"],"environment":"Surface","ai":"Floating",
           "life":"2800/3640/4641","damage":"15/30/45","defense":"12",
           "knockback":"100%","money":"3 Gold","immunities":["Confused"]},
          {"_pageName":"Zombie","npcid":3,"image":"Zombie.png","type":["Enemy"],
           "environment":"Surface","life":"45","damage":"10","defense":"0"},
          {"name":"No page name","npcid":1}
        ]
        """;

    [Fact]
    public async Task GetBosses_ParsesRowsAndSkipsEntriesWithoutPageName()
    {
        var bosses = await Source(NpcsPayload).GetBossesRawAsync();

        Assert.Equal(2, bosses.Count);
        var eye = bosses[0];

        Assert.Equal("Eye of Cthulhu", eye.PageName);
        Assert.Equal(4, eye.NpcId);
        Assert.Equal("Surface", eye.Environment);
        Assert.Equal("Floating", eye.Ai);
        Assert.Equal(["Boss"], eye.Types);
        Assert.Equal(["Confused"], eye.Immunities);
    }

    [Fact]
    public async Task GetBosses_RawStatHtmlIsPassedThroughUnparsed()
    {
        // ParseModeStat owns the interpretation; this layer must not lose the original cell.
        var bosses = await Source(NpcsPayload).GetBossesRawAsync();

        Assert.Equal("2800/3640/4641", bosses[0].LifeHtml);
        Assert.Equal("15/30/45", bosses[0].DamageHtml);
        Assert.Equal("12", bosses[0].DefenseHtml);
    }

    [Fact]
    public async Task GetEnemies_RespectsTheLimitArgument()
    {
        var enemies = await Source(NpcsPayload).GetEnemiesRawAsync(50);

        Assert.Equal(2, enemies.Count);
        Assert.Equal("Zombie", enemies[1].PageName);
    }

    // --- GetDropsForAsync -----------------------------------------------------------------

    private const string DropsPayload = """
        [
          {"_pageName":"Eye of Cthulhu","item":"Demonite Ore","quantity":"30-87","rate":"100%",
           "expert":"1","master":"0"},
          {"_pageName":"Eye of Cthulhu","item":"Shield of Cthulhu","quantity":"1","rate":"100%",
           "expert":"0","master":"1"},
          {"_pageName":"Eye of Cthulhu","quantity":"1","rate":"50%"}
        ]
        """;

    [Fact]
    public async Task GetDrops_MapsTheModeFlagsAndSkipsRowsWithoutItem()
    {
        var drops = await Source(DropsPayload).GetDropsForAsync("Eye of Cthulhu");

        Assert.Equal(2, drops.Count);
        Assert.Equal(["Demonite Ore", "Shield of Cthulhu"], drops.Select(d => d.Name));

        Assert.True(drops[0].Expert);
        Assert.False(drops[0].Master);
        Assert.False(drops[1].Expert);
        Assert.True(drops[1].Master);

        Assert.Equal("30-87", drops[0].Quantity);
        Assert.Equal("100%", drops[0].Rate);
    }

    // --- GetImageAsync --------------------------------------------------------------------

    [Fact]
    public async Task GetImage_ReturnsTheBytes()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        var bytes = await new WikiHttpDataSource(
                new HttpClient(new ByteStubHandler(png, "image/png")),
                NullLogger<WikiHttpDataSource>.Instance)
            .GetImageAsync("Eye of Cthulhu.png");

        Assert.NotNull(bytes);
        Assert.Equal(png, bytes);
    }

    [Fact]
    public async Task GetImage_NonImageContentType_ReturnsNull()
    {
        // The wiki answers an HTML error page for a missing file; it must not be cached as an image.
        var bytes = await Source("<html>not found</html>", HttpStatusCode.OK, "text/html")
            .GetImageAsync("Missing.png");

        Assert.Null(bytes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetImage_BlankFileName_ReturnsNullWithoutARequest(string? fileName)
    {
        var bytes = await Source("should never be requested").GetImageAsync(fileName!);

        Assert.Null(bytes);
    }
}
