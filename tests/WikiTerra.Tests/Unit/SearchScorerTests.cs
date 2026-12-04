using WikiTerra.Core.Dtos;
using WikiTerra.Core.Primitives;
using WikiTerra.Core.Text;

namespace WikiTerra.Tests.Unit;

/// <summary>
/// Site-wide search ranking. The scorer is pure, so every expectation here is exact
/// and must not depend on MySQL or culture-specific collation.
/// </summary>
public sealed class SearchScorerTests
{
    private static SearchDocument Boss(string slug, string title, string? subtitle = null, string body = "")
        => new(SearchEntityKind.Boss, slug, title, subtitle, "img.png", body);

    private static SearchDocument Item(string slug, string title, string? subtitle = null, string body = "")
        => new(SearchEntityKind.Item, slug, title, subtitle, "img.png", body);

    private static readonly SearchDocument EyeOfCthulhu =
        Boss("eye-of-cthulhu", "Eye of Cthulhu", "Pre-Hardmode boss", "A floating eye that spawns at night.");

    // --- Empty / degenerate queries -----------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Rank_BlankQuery_ReturnsEmpty(string query)
        => Assert.Empty(SearchScorer.Rank(query, [EyeOfCthulhu]));

    [Fact]
    public void Rank_NullQuery_ReturnsEmpty()
        => Assert.Empty(SearchScorer.Rank(null!, [EyeOfCthulhu]));

    [Fact]
    public void Rank_PunctuationOnlyQuery_ReturnsEmpty()
        => Assert.Empty(SearchScorer.Rank("!!!", [EyeOfCthulhu]));

    [Fact]
    public void Rank_NoDocuments_ReturnsEmpty()
        => Assert.Empty(SearchScorer.Rank("eye", []));

    [Fact]
    public void Rank_LimitZero_ReturnsEmpty()
        => Assert.Empty(SearchScorer.Rank("eye", [EyeOfCthulhu], limit: 0));

    // --- Exact beats partial ------------------------------------------------------------

    [Fact]
    public void Rank_ExactTitleBeatsPartialTitle()
    {
        var exact = Item("sword", "Sword");
        var partial = Item("gold-sword", "Gold Sword");

        var hits = SearchScorer.Rank("sword", [partial, exact]);

        Assert.Equal(2, hits.Count);
        Assert.Equal("Sword", hits[0].Title);
        Assert.True(hits[0].Score > hits[1].Score, "exact title must outrank a partial title");
    }

    [Fact]
    public void Rank_ShortTitleBeatsLongerSuperstringTitle()
    {
        var canonical = Boss("eye-of-cthulhu", "Eye of Cthulhu");
        var variant = Boss("true-eye-of-cthulhu", "True Eye of Cthulhu", body: "Summoned by the Lunatic Cultist.");

        var hits = SearchScorer.Rank("eye of cthulhu", [variant, canonical]);

        Assert.Equal("Eye of Cthulhu", hits[0].Title);
        Assert.True(hits[0].Score > hits[1].Score);
    }

    [Fact]
    public void Rank_ExactSingleWordTitle_GetsFullExactBonus()
    {
        var hits = SearchScorer.Rank("sword", [Item("sword", "Sword", "melee weapon", "Sword")]);

        // 100 exact title + 18 slug contains + 25 whole-query bonus + 8 body contains.
        Assert.Equal(151d, hits[0].Score);
    }

    [Fact]
    public void Rank_TitleMatchOutranksBodyOnlyMatch()
    {
        var titleHit = Item("magic-mirror", "Magic Mirror", null, "");
        var bodyHit = Item("ice-mirror", "Ice Mirror", null, "The magic mirror is better.");

        var hits = SearchScorer.Rank("magic", [bodyHit, titleHit]);

        Assert.Equal("Magic Mirror", hits[0].Title);
        Assert.True(hits[0].Score > hits[1].Score);
    }

    // --- All terms are required ---------------------------------------------------------

    [Fact]
    public void Rank_DocumentMissingOneTerm_IsExcluded()
    {
        var hits = SearchScorer.Rank("eye zombie", [EyeOfCthulhu]);
        Assert.Empty(hits);
    }

    [Fact]
    public void Rank_DocumentWithEveryTerm_IsIncluded()
    {
        var hits = SearchScorer.Rank("eye night", [EyeOfCthulhu]);
        Assert.Single(hits); // "night" only appears in the body
    }

    [Fact]
    public void Rank_TermOrderDoesNotMatter()
    {
        var forward = SearchScorer.Rank("eye cthulhu", [EyeOfCthulhu]);
        var reversed = SearchScorer.Rank("cthulhu eye", [EyeOfCthulhu]);

        Assert.Single(forward);
        Assert.Single(reversed);
        Assert.Equal(forward[0].Score, reversed[0].Score);
    }

    [Fact]
    public void Rank_RepeatedTerms_AreCountedOnce()
    {
        var once = SearchScorer.Rank("eye", [EyeOfCthulhu]);
        var thrice = SearchScorer.Rank("eye eye eye", [EyeOfCthulhu]);

        Assert.Equal(once[0].Score, thrice[0].Score);
    }

    // --- Whole-phrase bonus -------------------------------------------------------------

    [Fact]
    public void Rank_WholePhraseMatch_BeatsScatteredWords()
    {
        var phrase = Item("terra-blade", "Terra Blade", null, "");
        var scattered = Item("blade", "Terra", null, "This blade cuts stone.");

        var hits = SearchScorer.Rank("terra blade", [scattered, phrase]);

        Assert.Equal("Terra Blade", hits[0].Title);
        Assert.True(hits[0].Score > hits[1].Score, "phrase bonus must lift the phrase match above scattered hits");
    }

    [Fact]
    public void Rank_WholePhraseBonus_IsAppliedOnlyWhenTitleHasThePhrase()
    {
        // Same doc, with and without the phrase in the title.
        var withPhrase = SearchScorer.Rank("terra blade", [Item("x", "Terra Blade")])[0].Score;
        var withoutPhrase = SearchScorer.Rank("terra blade", [Item("x", "Blade of Terra")])[0].Score;

        Assert.True(withPhrase > withoutPhrase);
    }

    // --- Determinism --------------------------------------------------------------------

    [Fact]
    public void Rank_SameInput_ProducesSameOutputTwice()
    {
        SearchDocument[] docs =
        [
            Item("zenith-sword", "Zenith Sword"),
            Item("alpha-sword", "Alpha Sword"),
            Boss("sword-spirit", "Sword Spirit")
        ];

        var first = SearchScorer.Rank("sword", docs);
        var second = SearchScorer.Rank("sword", docs);

        Assert.Equal(first.Select(h => h.Slug), second.Select(h => h.Slug));
        Assert.Equal(first.Select(h => h.Score), second.Select(h => h.Score));
    }

    [Fact]
    public void Rank_InputOrderDoesNotChangeResultOrder()
    {
        SearchDocument[] docs =
        [
            Item("zenith-sword", "Zenith Sword"),
            Item("alpha-sword", "Alpha Sword")
        ];

        var forward = SearchScorer.Rank("sword", docs);
        var reversed = SearchScorer.Rank("sword", docs.Reverse().ToArray());

        Assert.Equal(forward.Select(h => h.Slug), reversed.Select(h => h.Slug));
    }

    [Fact]
    public void Rank_TiesAreBrokenAlphabeticallyByTitle()
    {
        SearchDocument[] docs =
        [
            Item("zenith-sword", "Zenith Sword"),
            Item("alpha-sword", "Alpha Sword"),
            Item("mimic-sword", "Mimic Sword")
        ];

        var hits = SearchScorer.Rank("sword", docs);

        Assert.Equal(3, hits.Count);
        Assert.Equal(hits.Select(h => h.Title).OrderBy(t => t, StringComparer.Ordinal).ToList(),
            hits.Select(h => h.Title).ToList());
    }

    [Fact]
    public void Rank_ScoresAreDescending()
    {
        SearchDocument[] docs =
        [
            Item("sword", "Sword"),
            Item("gold-sword", "Gold Sword"),
            Item("swordfish", "Swordfish", null, "A fish that is also sword-like.")
        ];

        var hits = SearchScorer.Rank("sword", docs);
        var scores = hits.Select(h => h.Score).ToList();

        Assert.Equal(scores.OrderByDescending(s => s).ToList(), scores);
    }

    // --- Filters ------------------------------------------------------------------------

    [Fact]
    public void Rank_KindFilter_KeepsOnlyThatKind()
    {
        SearchDocument[] docs =
        [
            Boss("eye-of-cthulhu", "Eye of Cthulhu"),
            Item("eye-of-cthulhu-item", "Eye of Cthulhu Relic"),
            new(SearchEntityKind.Enemy, "eye-zombie", "Eye Zombie", null, null, "")
        ];

        var hits = SearchScorer.Rank("eye", docs, new SearchFilters(Kind: SearchEntityKind.Item));

        Assert.All(hits, h => Assert.Equal(SearchEntityKind.Item, h.Kind));
        Assert.Single(hits);
    }

    [Fact]
    public void Rank_NoKindFilter_ReturnsEveryKind()
    {
        SearchDocument[] docs =
        [
            Boss("eye-of-cthulhu", "Eye of Cthulhu"),
            Item("eye-relic", "Eye Relic"),
            new(SearchEntityKind.Enemy, "eye-zombie", "Eye Zombie", null, null, "")
        ];

        var hits = SearchScorer.Rank("eye", docs);

        Assert.Equal(3, hits.Count);
        Assert.Equal(3, hits.Select(h => h.Kind).Distinct().Count());
    }

    [Fact]
    public void Rank_EmptyFiltersObject_BehavesLikeNoFilter()
    {
        SearchDocument[] docs = [Boss("eye-of-cthulhu", "Eye of Cthulhu"), Item("eye-relic", "Eye Relic")];

        Assert.Equal(2, SearchScorer.Rank("eye", docs, new SearchFilters()).Count);
    }

    [Fact]
    public void Rank_FiltersForOtherFieldsAreIgnoredByTheScorer()
    {
        // Tier/Environment/Hardmode filtering happens in the repository; the pure scorer only knows Kind.
        var hits = SearchScorer.Rank("eye", [EyeOfCthulhu],
            new SearchFilters(Kind: null, Tier: "Hardmode", Environment: "Surface", Hardmode: true));

        Assert.Single(hits);
    }

    // --- Limit --------------------------------------------------------------------------

    [Fact]
    public void Rank_RespectsLimit()
    {
        var docs = Enumerable.Range(0, 30)
            .Select(i => Item($"sword-{i}", $"Sword {i}"))
            .ToList();

        Assert.Equal(5, SearchScorer.Rank("sword", docs, limit: 5).Count);
        Assert.Equal(20, SearchScorer.Rank("sword", docs).Count); // default limit
        Assert.Equal(30, SearchScorer.Rank("sword", docs, limit: 100).Count);
    }

    [Fact]
    public void Rank_LimitKeepsTheHighestScoringDocuments()
    {
        var docs = new List<SearchDocument>
        {
            Item("gold-sword", "Gold Sword"),
            Item("sword", "Sword")
        };

        var top = SearchScorer.Rank("sword", docs, limit: 1);

        Assert.Single(top);
        Assert.Equal("Sword", top[0].Title);
    }

    // --- Normalization ------------------------------------------------------------------

    [Theory]
    [InlineData("Círculo", "circulo")]
    [InlineData("Círculo Mágico", "circulo magico")]
    [InlineData("  Double   Space  ", "double space")]
    [InlineData("Eye of Cthulhu", "eye of cthulhu")]
    [InlineData("Ñandú", "nandu")]
    public void Normalize_LowercasesStripsAccentsAndCollapsesSpaces(string input, string expected)
        => Assert.Equal(expected, SearchScorer.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_BlankInput_ReturnsEmpty(string? input)
        => Assert.Equal("", SearchScorer.Normalize(input));

    [Fact]
    public void Normalize_ReplacesPunctuationWithSpaces()
        => Assert.Equal("0x33 s aviators", SearchScorer.Normalize("0x33's Aviators"));

    [Fact]
    public void Rank_AccentInsensitiveMatch_BothDirections()
    {
        var doc = Item("circulo-magico", "Círculo Mágico");

        Assert.Single(SearchScorer.Rank("circulo", [doc]));
        Assert.Single(SearchScorer.Rank("círculo", [doc]));
        Assert.Single(SearchScorer.Rank("CIRCULO", [doc]));
        Assert.Single(SearchScorer.Rank("magico", [doc]));
    }

    [Fact]
    public void Rank_AccentInsensitiveQuery_EqualsUnaccentedQueryScore()
    {
        var doc = Item("circulo-magico", "Círculo Mágico");

        Assert.Equal(
            SearchScorer.Rank("circulo", [doc])[0].Score,
            SearchScorer.Rank("círculo", [doc])[0].Score);
    }

    [Theory]
    [InlineData("Eye of Cthulhu", new[] { "eye", "of", "cthulhu" })]
    [InlineData("  eye   EYE  ", new[] { "eye" })]
    public void Tokenize_ReturnsDistinctLowerCaseTerms(string query, string[] expected)
        => Assert.Equal(expected, SearchScorer.Tokenize(query));

    [Fact]
    public void Tokenize_BlankQuery_ReturnsEmpty()
        => Assert.Empty(SearchScorer.Tokenize("!!!"));

    // --- Slug / subtitle contributions ---------------------------------------------------

    [Fact]
    public void Rank_SlugIsSearchableWithoutDashes()
    {
        var doc = Boss("eye-of-cthulhu", "EoC", body: "");

        Assert.Single(SearchScorer.Rank("cthulhu", [doc]));
    }

    [Fact]
    public void Rank_SubtitleIsSearchable()
    {
        var doc = Boss("eoc", "EoC", "Pre-Hardmode boss");

        Assert.Single(SearchScorer.Rank("hardmode", [doc]));
    }

    [Fact]
    public void Score_ReturnsZeroWhenATermIsAbsent()
    {
        var terms = SearchScorer.Tokenize("eye squid");
        Assert.Equal(0d, SearchScorer.Score(terms, EyeOfCthulhu));
    }

    /// <summary>
    /// Regression guard for a fixed bug (src/WikiTerra.Core/Text/SearchScorer.cs, Score): with an
    /// empty term list the whole-query bonus block used to run and return 25 (ExactAliasMatch).
    /// </summary>
    [Fact]
    public void Score_WithNoTerms_ReturnsZero()
        => Assert.Equal(0d, SearchScorer.Score([], EyeOfCthulhu));

    // --- Hit payload --------------------------------------------------------------------

    [Fact]
    public void Rank_HitCarriesDocumentMetadata()
    {
        var hit = Assert.Single(SearchScorer.Rank("eye", [EyeOfCthulhu]));

        Assert.Equal(SearchEntityKind.Boss, hit.Kind);
        Assert.Equal("eye-of-cthulhu", hit.Slug);
        Assert.Equal("Eye of Cthulhu", hit.Title);
        Assert.Equal("Pre-Hardmode boss", hit.Subtitle);
        Assert.Equal("img.png", hit.ImageFile);
        Assert.True(hit.Score > 0);
    }
}
