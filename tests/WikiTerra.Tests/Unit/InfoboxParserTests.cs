using WikiTerra.Data.Wiki;

namespace WikiTerra.Tests.Unit;

/// <summary>
/// Reads the rendered infobox rows the importer uses to fix the authoritative per-mode boss
/// stats (the Cargo rows report per-part numbers for Moon Lord / Golem / Destroyer, so the
/// rendered "Max Life" row is the only place holding the official 2800/3640/4641 totals).
/// Pure string parsing: no HTTP, no database.
/// </summary>
public sealed class InfoboxParserTests
{
    /// <summary>Rendered infobox shape: one &lt;tr&gt; per row with a label cell and value cells.</summary>
    private static string InfoboxRow(string label, params string[] values)
        => $"<tr><th>{label}</th>" + string.Concat(values.Select(v => $"<td>{v}</td>")) + "</tr>";

    private static string EyeOfCthulhuInfobox() =>
        "<table class=\"infobox\">" +
        InfoboxRow("Max Life", "2800", "3640", "4641") +
        InfoboxRow("Damage", "15", "30", "45") +
        InfoboxRow("Defense", "12", "18", "24") +
        InfoboxRow("KB Resist", "100%") +
        InfoboxRow("Coins", "3 Gold") +
        "</table>";

    // --- Parse ---------------------------------------------------------------------------

    [Fact]
    public void Parse_EyeOfCthulhuInfobox_ReadsEveryRow()
    {
        var stats = InfoboxParser.Parse(EyeOfCthulhuInfobox());

        Assert.NotNull(stats.LifeRow);
        Assert.NotNull(stats.DamageRow);
        Assert.NotNull(stats.DefenseRow);
        Assert.NotNull(stats.KnockbackRow);
        Assert.NotNull(stats.MoneyRow);

        // The per-mode cells stay separated by the row delimiter instead of being glued together.
        foreach (var value in new[] { "2800", "3640", "4641" })
            Assert.Contains(value, stats.LifeRow);
        foreach (var value in new[] { "15", "30", "45" })
            Assert.Contains(value, stats.DamageRow);
        foreach (var value in new[] { "12", "18", "24" })
            Assert.Contains(value, stats.DefenseRow);

        Assert.Contains("100%", stats.KnockbackRow);
        Assert.Contains("3 Gold", stats.MoneyRow);
    }

    [Fact]
    public void Parse_LifeRow_FeedsTheThreeOfficialModes()
    {
        var (classic, expert, master) = InfoboxParser.Parse(EyeOfCthulhuInfobox()).Life();

        Assert.Equal(2800d, classic);
        Assert.Equal(3640d, expert);
        Assert.Equal(4641d, master);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_BlankHtml_ReturnsEmptyStats(string? html)
    {
        var stats = InfoboxParser.Parse(html);

        Assert.Null(stats.LifeRow);
        Assert.Null(stats.DamageRow);
        Assert.Null(stats.DefenseRow);
        Assert.Null(stats.KnockbackRow);
        Assert.Null(stats.MoneyRow);
        Assert.Equal((null, null, null), stats.Life());
    }

    [Fact]
    public void Parse_HtmlWithoutAnyKnownLabel_ReturnsEmptyStats()
    {
        var stats = InfoboxParser.Parse("<tr><td>Something else</td><td>1</td></tr>");

        Assert.Null(stats.LifeRow);
        Assert.Null(stats.DamageRow);
        Assert.Null(stats.DefenseRow);
    }

    [Fact]
    public void Parse_AnonymousTableRowWithoutCells_IsIgnored()
    {
        var stats = InfoboxParser.Parse("<tr></tr>" + InfoboxRow("Max Life", "2800", "3640", "4641"));

        Assert.NotNull(stats.LifeRow);
        Assert.Equal((2800d, 3640d, 4641d), stats.Life());
    }

    [Fact]
    public void Parse_LabelIsCaseInsensitive()
    {
        var stats = InfoboxParser.Parse(
            "<tr><td>MAX LIFE</td><td>2800</td><td>3640</td><td>4641</td></tr>");

        Assert.Equal((2800d, 3640d, 4641d), stats.Life());
    }

    [Fact]
    public void Parse_OnlyTheFirstRowPerLabelIsKept()
    {
        var stats = InfoboxParser.Parse(
            InfoboxRow("Max Life", "2800", "3640", "4641") +
            InfoboxRow("Max Life", "9999", "9999", "9999"));

        Assert.NotNull(stats.LifeRow);
        Assert.DoesNotContain("9999", stats.LifeRow);
        Assert.Equal((2800d, 3640d, 4641d), stats.Life());
    }

    [Fact]
    public void Parse_ValueRowIsClippedTo160Characters()
    {
        // Sound/notes rows are long prose; only the head of the row is a value.
        var noise = string.Concat(Enumerable.Repeat("lorem ipsum ", 30));

        var stats = InfoboxParser.Parse(InfoboxRow("Max Life", noise));

        Assert.NotNull(stats.LifeRow);
        Assert.Equal(160, stats.LifeRow!.Length);
    }

    // --- InfoboxStats.Life: (total) rows ------------------------------------------------

    [Theory]
    [InlineData("145000 217500 277311 (total)", 145000d, 217500d, 277311d)]
    [InlineData("60000 / 90000 / 114749 (total)", 60000d, 90000d, 114749d)]
    [InlineData("8000 / 12000 / 15300 (Total)", 8000d, 12000d, 15300d)]
    public void Life_TotalRow_KeepsTheTotalTriple(string row, double classic, double expert, double master)
    {
        var stats = new InfoboxStats { LifeRow = row };

        Assert.Equal((classic, expert, master), stats.Life());
    }

    [Fact]
    public void Life_TotalRow_DropsPerPartNumbersAfterTheTotalSegment()
    {
        var stats = new InfoboxStats { LifeRow = "145000 217500 277311 (total) (head) 30000 45000 57375" };

        Assert.Equal((145000d, 217500d, 277311d), stats.Life());
    }

    // --- InfoboxStats.Life: Cargo-style rows --------------------------------------------

    [Fact]
    public void Life_MultiPartRowWithoutTotal_KeepsTheLeadingTriple()
    {
        var stats = new InfoboxStats { LifeRow = "30000 45000 57375 5000 7500 9562" };

        Assert.Equal((30000d, 45000d, 57375d), stats.Life());
    }

    [Fact]
    public void Life_SingleNumber_LeavesExpertAndMasterNull()
    {
        var stats = new InfoboxStats { LifeRow = "100" };

        Assert.Equal((100d, null, null), stats.Life());
    }

    [Fact]
    public void Life_TwoNumbers_LeaveMasterNull()
    {
        var stats = new InfoboxStats { LifeRow = "100 200" };

        Assert.Equal((100d, 200d, null), stats.Life());
    }

    [Fact]
    public void Life_DecimalsAreKept()
    {
        var stats = new InfoboxStats { LifeRow = "12.5 18.75 25" };

        Assert.Equal((12.5d, 18.75d, 25d), stats.Life());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("N/A")]
    public void Life_NoNumbers_ReturnsAllNulls(string? row)
    {
        var stats = new InfoboxStats { LifeRow = row };

        Assert.Equal((null, null, null), stats.Life());
    }

    // --- End-to-end: rendered infobox drives the imported values -------------------------

    [Fact]
    public void Parse_ThenLife_MoonLordStyleTotalRow()
    {
        // Moon Lord reports per-part life in Cargo; the infobox holds the official total.
        var html = "<table>" + InfoboxRow("Max Life", "145000 217500 277311 (total)") + "</table>";

        var (classic, expert, master) = InfoboxParser.Parse(html).Life();

        Assert.Equal(145000d, classic);
        Assert.Equal(217500d, expert);
        Assert.Equal(277311d, master);
    }
}
