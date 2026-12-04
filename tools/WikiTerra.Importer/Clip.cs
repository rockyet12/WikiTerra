namespace WikiTerra.Importer;

/// <summary>
/// Truncation helpers. The wiki occasionally returns long note rows where the schema expects a
/// short label; clipping at the boundary keeps one noisy row from failing a whole batch.
/// </summary>
internal static class Clip
{
    public static string? To(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max].TrimEnd();
    }

    public static string Require(string value, int max)
        => value.Length <= max ? value : value[..max].TrimEnd();
}
