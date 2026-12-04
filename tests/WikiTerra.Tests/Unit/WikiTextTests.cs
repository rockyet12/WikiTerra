using WikiTerra.Core.Primitives;
using WikiTerra.Core.Text;

namespace WikiTerra.Tests.Unit;

/// <summary>
/// Parsing of the messy HTML fragments that CargoExport/`prop=extracts` return.
/// Every literal here is taken from what terraria.wiki.gg actually ships
/// (Eye of Cthulhu: 2800/3640/4641 life, damage 15/30/45, defense 12).
/// </summary>
public sealed class WikiTextTests
{
    // --- ParseModeStat ------------------------------------------------------------------

    [Fact]
    public void ParseModeStat_EyeOfCthulhuLife_ReturnsClassicExpertMaster()
    {
        var (classic, expert, master) = WikiText.ParseModeStat("2800/3640/4641");

        Assert.Equal(2800d, classic);
        Assert.Equal(3640d, expert);
        Assert.Equal(4641d, master);
    }

    [Fact]
    public void ParseModeStat_EyeOfCthulhuDamage_ReturnsThreeModes()
    {
        var (classic, expert, master) = WikiText.ParseModeStat("15/30/45");

        Assert.Equal(15d, classic);
        Assert.Equal(30d, expert);
        Assert.Equal(45d, master);
    }

    [Theory]
    [InlineData("12", 12, 12, 12)]
    [InlineData(" 12 ", 12, 12, 12)]
    [InlineData("0", 0, 0, 0)]
    public void ParseModeStat_SingleValue_IsRepeatedForEveryMode(
        string input, double classic, double expert, double master)
    {
        var (c, e, m) = WikiText.ParseModeStat(input);

        Assert.Equal(classic, c);
        Assert.Equal(expert, e);
        Assert.Equal(master, m);
    }

    [Fact]
    public void ParseModeStat_TwoValues_RepeatsTheSecondForMaster()
    {
        var (classic, expert, master) = WikiText.ParseModeStat("100/200");

        Assert.Equal(100d, classic);
        Assert.Equal(200d, expert);
        Assert.Equal(200d, master);
    }

    [Fact]
    public void ParseModeStat_NullOrEmpty_ReturnsNulls()
    {
        Assert.Equal((null, null, null), WikiText.ParseModeStat(null));
        Assert.Equal((null, null, null), WikiText.ParseModeStat(""));
        Assert.Equal((null, null, null), WikiText.ParseModeStat("   "));
    }

    [Fact]
    public void ParseModeStat_HtmlSpans_AreStrippedBeforeSplitting()
    {
        const string html =
            "<span style=\"color:#E0E0E0\">2800</span>/<span class=\"e\">3640</span>/<span class=\"m\">4641</span>";

        var (classic, expert, master) = WikiText.ParseModeStat(html);

        Assert.Equal(2800d, classic);
        Assert.Equal(3640d, expert);
        Assert.Equal(4641d, master);
    }

    [Fact]
    public void ParseModeStat_EncodedSlashesAndEntities_AreDecoded()
    {
        var (classic, expert, master) = WikiText.ParseModeStat("2800&#47;3640&#47;4641");

        Assert.Equal(2800d, classic);
        Assert.Equal(3640d, expert);
        Assert.Equal(4641d, master);
    }

    [Fact]
    public void ParseModeStat_ThousandsSeparators_AreIgnored()
    {
        var (classic, expert, master) = WikiText.ParseModeStat("1,200/1,560/2,000");

        Assert.Equal(1200d, classic);
        Assert.Equal(1560d, expert);
        Assert.Equal(2000d, master);
    }

    [Fact]
    public void ParseModeStat_TrailingModeLabels_AreDropped()
    {
        // The wiki sometimes annotates the cell: "2800/3640/4641 (Classic/Expert/Master)".
        var (classic, expert, master) = WikiText.ParseModeStat("2800/3640/4641 (Classic/Expert/Master)");

        Assert.Equal(2800d, classic);
        Assert.Equal(3640d, expert);
        Assert.Equal(4641d, master);
    }

    [Fact]
    public void ParseModeStat_DecimalsArePreserved()
    {
        var (classic, expert, master) = WikiText.ParseModeStat("12.5/18.75/25");

        Assert.Equal(12.5d, classic);
        Assert.Equal(18.75d, expert);
        Assert.Equal(25d, master);
    }

    [Fact]
    public void ParseModeStat_NonNumeric_ReturnsNulls()
        => Assert.Equal((null, null, null), WikiText.ParseModeStat("N/A"));

    [Fact]
    public void ParseModeStat_HugeLifeValue_StaysExact()
    {
        var (classic, expert, master) = WikiText.ParseModeStat("126500/189750/246674");

        Assert.Equal(126500d, classic);
        Assert.Equal(189750d, expert);
        Assert.Equal(246674d, master);
    }

    // --- ExtractNumber ------------------------------------------------------------------

    [Fact]
    public void ExtractNumber_HandlesUnicodeMinus()
        => Assert.Equal(-5d, WikiText.ExtractNumber("−5"));

    [Fact]
    public void ExtractNumber_NoDigits_ReturnsNull()
        => Assert.Null(WikiText.ExtractNumber("abc"));

    // --- StripHtml ----------------------------------------------------------------------

    [Fact]
    public void StripHtml_NullOrEmpty_ReturnsEmptyString()
    {
        Assert.Equal("", WikiText.StripHtml(null));
        Assert.Equal("", WikiText.StripHtml(""));
    }

    [Fact]
    public void StripHtml_BrSelfClosing_BecomesSpace_NotGlued()
        => Assert.Equal("Line one Line two", WikiText.StripHtml("Line one<br/>Line two"));

    [Theory]
    [InlineData("A<br />B", "A B")]
    [InlineData("A<br>B", "A B")]
    [InlineData("A<BR/>B", "A B")]
    public void StripHtml_EveryBreakVariant_BecomesSpace(string input, string expected)
        => Assert.Equal(expected, WikiText.StripHtml(input));

    [Fact]
    public void StripHtml_DecodesQuotEntity()
        => Assert.Equal("\"Terraria\" is a game", WikiText.StripHtml("&quot;Terraria&quot; is a game"));

    [Fact]
    public void StripHtml_DecodesCommonEntities()
        => Assert.Equal("2 < 3 & 4 > 1", WikiText.StripHtml("2 &lt; 3 &amp; 4 &gt; 1"));

    [Fact]
    public void StripHtml_DecodesNbspAndCollapsesWhitespace()
        => Assert.Equal("Hello world", WikiText.StripHtml("Hello&nbsp;   world"));

    [Fact]
    public void StripHtml_RemovesNestedTags_AndTrims()
        => Assert.Equal("Eye of Cthulhu", WikiText.StripHtml("<div class=\"npc\"><b>Eye</b> of <i>Cthulhu</i></div>"));

    [Fact]
    public void StripHtml_KeepsInnerTextOfLinks()
        => Assert.Equal("Gel x5-10", WikiText.StripHtml("<a href=\"/wiki/Gel\" title=\"Gel\">Gel</a> x5-10"));

    [Fact]
    public void StripHtml_ScriptStyleContent_IsNotSpecialised()
    {
        // Documented current behaviour: only tags are removed, the text between them survives.
        Assert.Equal("alert(1)", WikiText.StripHtml("<script>alert(1)</script>"));
    }

    [Fact]
    public void Decode_CollapsesWhitespaceAndTrims()
        => Assert.Equal("a b c", WikiText.Decode("  a \n\t b   c  "));

    // --- ExtractImageFile ---------------------------------------------------------------

    [Fact]
    public void ExtractImageFile_EyeOfCthulhuPhaseOne_ReturnsUrlSafeFileName()
    {
        var file = WikiText.ExtractImageFile("[[File:Eye of Cthulhu (Phase 1).gif|caption|link=]]");

        Assert.Equal("Eye_of_Cthulhu_(Phase_1).gif", file);
    }

    [Fact]
    public void ExtractImageFile_SimpleFileRef_KeepsExtension()
        => Assert.Equal("Queen_Bee.png", WikiText.ExtractImageFile("[[File:Queen_Bee.png]]"));

    [Fact]
    public void ExtractImageFile_ImageAlias_IsAccepted()
        => Assert.Equal("Plantera.png", WikiText.ExtractImageFile("[[Image:Plantera.png|thumb|200px]]"));

    [Fact]
    public void ExtractImageFile_WithEntities_IsDecoded()
        => Assert.Equal("Eye_of_Cthulhu_(Phase_1).gif",
            WikiText.ExtractImageFile("[[File:Eye of Cthulhu (Phase 1).gif&#124;300px|link=]]"));

    [Fact]
    public void ExtractImageFile_WithAmpEntity_DecodesAndUnderscores()
        => Assert.Equal("Fish_&_Chips.png", WikiText.ExtractImageFile("[[File:Fish &amp; Chips.png|caption]]"));

    [Fact]
    public void ExtractImageFile_BareFileName_IsNormalised()
    {
        Assert.Equal("Eye_of_Cthulhu.png", WikiText.ExtractImageFile("Eye of Cthulhu.png"));
        Assert.Equal("Eye_of_Cthulhu.png", WikiText.ExtractImageFile("  Eye_of_Cthulhu.png  "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ExtractImageFile_BlankInput_ReturnsNull(string? input)
        => Assert.Null(WikiText.ExtractImageFile(input));

    // --- Slugify ------------------------------------------------------------------------

    [Theory]
    [InlineData("Eye of Cthulhu", "eye-of-cthulhu")]
    [InlineData("Wall of Flesh", "wall-of-flesh")]
    [InlineData("The Twins", "the-twins")]
    [InlineData("King Slime", "king-slime")]
    public void Slugify_RealBossNames_MatchCanonicalProgressionSlugs(string name, string expected)
        => Assert.Equal(expected, WikiText.Slugify(name));

    [Fact]
    public void Slugify_AccentsAreStripped()
    {
        Assert.Equal("circulo", WikiText.Slugify("Círculo"));
        Assert.Equal("nandu", WikiText.Slugify("Ñandú"));
        Assert.Equal("cafe", WikiText.Slugify("Café"));
    }

    [Fact]
    public void Slugify_ApostropheBecomesDash()
        => Assert.Equal("0x33-s-aviators", WikiText.Slugify("0x33's Aviators"));

    [Fact]
    public void Slugify_TypographicApostropheBecomesDash()
        => Assert.Equal("0x33-s-aviators", WikiText.Slugify("0x33’s Aviators"));

    [Fact]
    public void Slugify_ParenthesesAreDropped()
        => Assert.Equal("eye-of-cthulhu-phase-1", WikiText.Slugify("Eye of Cthulhu (Phase 1)"));

    [Fact]
    public void Slugify_PunctuationAndSeparatorsCollapse()
        => Assert.Equal("terra-blade", WikiText.Slugify("  Terra///Blade!!  "));

    [Fact]
    public void Slugify_UnderscoresAndCasingAreNormalised()
        => Assert.Equal("upper-case", WikiText.Slugify("UPPER_Case"));

    [Fact]
    public void Slugify_EmojiAreDropped()
        => Assert.Equal("espada-de-fuego", WikiText.Slugify("Espada de Fuego 🔥"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    public void Slugify_BlankOrPunctuationOnly_ReturnsEmpty(string? input)
        => Assert.Equal("", WikiText.Slugify(input));

    [Fact]
    public void Slugify_IsIdempotent()
    {
        const string name = "Eye of Cthulhu (Phase 1)";
        var once = WikiText.Slugify(name);
        Assert.Equal(once, WikiText.Slugify(once));
    }

    // --- ClassifyTier -------------------------------------------------------------------

    [Theory]
    [InlineData("Lunar Events", null, "Lunar Events")]
    [InlineData(null, "Part of the Lunar Events.", "Celestial Pillars")]
    [InlineData("Surface", "A Moon Lord summon.", "Moon Lord")]
    [InlineData("Martian Madness", null, "Martian Madness")]
    public void ClassifyTier_LunarAndEndgameContent_IsPostMoonLord(
        string? environment, string? summary, string? pageName)
        => Assert.Equal(nameof(ContentTier.PostMoonLord), WikiText.ClassifyTier(environment, summary, pageName));

    [Theory]
    [InlineData("Frost Moon")]
    [InlineData("Pumpkin Moon")]
    [InlineData("Pirate Invasion")]
    [InlineData("Goblin Army")]
    [InlineData("Frost Legion")]
    [InlineData("Solar Eclipse")]
    [InlineData("Old One's Army")]
    [InlineData("Lantern Night")]
    public void ClassifyTier_EventContent_IsEvent(string environment)
        => Assert.Equal(nameof(ContentTier.Event), WikiText.ClassifyTier(environment, null, null));

    [Fact]
    public void ClassifyTier_EventIsCaseInsensitive()
        => Assert.Equal(nameof(ContentTier.Event), WikiText.ClassifyTier("FROST MOON", null, null));

    [Theory]
    [InlineData("Hardmode")]
    [InlineData("hard mode")]
    [InlineData("Underground Hallow (Hardmode)")]
    public void ClassifyTier_HardmodeContent_IsHardmode(string environment)
        => Assert.Equal(nameof(ContentTier.Hardmode), WikiText.ClassifyTier(environment, null, null));

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("Surface", null, null)]
    [InlineData("Underground", "A common enemy.", "Zombie")]
    [InlineData("", "", "")]
    public void ClassifyTier_PlainContent_IsPreHardmode(string? environment, string? summary, string? pageName)
        => Assert.Equal(nameof(ContentTier.PreHardmode), WikiText.ClassifyTier(environment, summary, pageName));

    [Fact]
    public void ClassifyTier_MoonLordBeatsEventBecauseItIsCheckedFirst()
        => Assert.Equal(nameof(ContentTier.PostMoonLord), WikiText.ClassifyTier("Moon Lord", null, "Lunar Events"));

    /// <summary>
    /// Regression guard for a fixed bug (src/WikiTerra.Core/Text/WikiText.cs, ClassifyTier):
    /// the "hardmode" substring test used to match "pre-Hardmode", so every pre-Hardmode boss
    /// whose summary mentioned the word was labelled Hardmode in navigation and filters.
    /// </summary>
    [Fact]
    public void ClassifyTier_PreHardmodeMention_ShouldStayPreHardmode()
        => Assert.Equal(nameof(ContentTier.PreHardmode),
            WikiText.ClassifyTier("Surface", "King Slime is a pre-Hardmode boss.", "King Slime"));

    [Theory]
    [InlineData("King Slime is a pre-Hardmode boss.")]
    [InlineData("This is pre-hardmode content.")]
    [InlineData("Bosses in Pre-Hardmode are weaker.")]
    public void ClassifyTier_NegatedHardmodeMentions_DoNotBecomeHardmode(string summary)
        => Assert.Equal(nameof(ContentTier.PreHardmode), WikiText.ClassifyTier("Surface", summary, null));
}
