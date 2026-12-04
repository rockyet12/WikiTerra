namespace WikiTerra.Tests.Integration;

/// <summary>
/// Local image cache under wwwroot/media. The UI never hotlinks terraria.wiki.gg, so a
/// missing file is a broken thumbnail/detail page.
/// </summary>
[Trait("Category", "Media")]
public sealed class MediaAssetTests
{
    private static readonly string[] AllowedExtensions = [".png", ".gif", ".jpg", ".jpeg", ".webp", ".bmp"];

    private static string[] Files()
    {
        var directory = IntegrationEnvironment.MediaDirectory;
        if (!Directory.Exists(directory)) return [];
        return Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
            .Where(f => AllowedExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .ToArray();
    }

    [MediaFact]
    public void MediaDirectoryExists()
        => Assert.True(Directory.Exists(IntegrationEnvironment.MediaDirectory),
            $"no existe {IntegrationEnvironment.MediaDirectory}");

    [MediaFact]
    public void AtLeastOneHundredImagesAreCached()
    {
        var files = Files();
        Assert.True(files.Length >= 100, $"solo {files.Length} imágenes en {IntegrationEnvironment.MediaDirectory} (esperado >= 100)");
    }

    [MediaFact]
    public void EyeOfCthulhuImageIsCached()
    {
        var files = Files();
        Assert.True(files.Length > 0, "no hay imágenes cacheadas");
        Assert.Contains(files, f => Path.GetFileName(f).Contains("Eye of Cthulhu", StringComparison.OrdinalIgnoreCase)
                                 || Path.GetFileName(f).Contains("Eye_of_Cthulhu", StringComparison.OrdinalIgnoreCase));
    }

    [MediaFact]
    public void KeyBossImagesAreCached()
    {
        var names = Files().Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] expected =
        [
            "King Slime.png", "Eater of Worlds.png", "Queen Bee.png",
            "Skeletron.png", "Wall of Flesh.png", "The Twins.png",
            "The Destroyer.png", "Skeletron Prime.png", "Plantera.png",
            "Golem.png", "Duke Fishron.png", "Lunatic Cultist.png", "Moon Lord.png"
        ];

        var missing = expected.Where(e => !names.Contains(e)).ToList();
        Assert.True(missing.Count == 0,
            $"imágenes clave ausentes en {IntegrationEnvironment.MediaDirectory}: {string.Join(", ", missing)}");
    }

    [MediaFact]
    public void EveryBossImageFileExistsOnDisk()
    {
        using var connection = new MySqlConnector.MySqlConnection(IntegrationEnvironment.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT slug, image_file FROM bosses WHERE image_file IS NOT NULL AND image_file <> ''";
        using var reader = command.ExecuteReader();

        var directory = IntegrationEnvironment.MediaDirectory;
        var missing = new List<string>();
        while (reader.Read())
        {
            var slug = reader.GetString(0);
            var file = reader.GetString(1);
            var path = Path.Combine(directory, file);
            if (!File.Exists(path)) missing.Add($"{slug} -> {file}");
        }

        Assert.True(missing.Count == 0,
            $"{missing.Count} jefes apuntan a imágenes inexistentes: {string.Join("; ", missing.Take(10))}");
    }

    [MediaFact]
    public void CachedImagesAreNotEmpty()
    {
        var broken = Files().Where(f => new FileInfo(f).Length == 0).Select(Path.GetFileName).ToList();
        Assert.True(broken.Count == 0, $"imágenes de 0 bytes: {string.Join(", ", broken.Take(10))}");
    }
}

/// <summary>A [Fact] that skips itself while the local media cache does not exist yet.</summary>
public sealed class MediaFactAttribute : FactAttribute
{
    public MediaFactAttribute()
    {
        if (!Directory.Exists(IntegrationEnvironment.MediaDirectory))
            Skip = $"media: {IntegrationEnvironment.MediaDirectory} no existe todavía";
    }
}
