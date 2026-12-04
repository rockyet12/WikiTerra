namespace WikiTerra.Web.Components.Shared;

/// <summary>
/// Builds URLs for cached wiki media served from <c>wwwroot/media</c>.
/// Every path segment is escaped independently so names with spaces, apostrophes or
/// parentheses (extremely common on the wiki) keep working.
/// </summary>
public static class MediaUrl
{
    public const string BossPlaceholder = "/img/placeholder-boss.svg";
    public const string ItemPlaceholder = "/img/placeholder-item.svg";
    public const string EnemyPlaceholder = "/img/placeholder-enemy.svg";
    public const string PlayerPlaceholder = "/img/placeholder-boss.svg";

    /// <summary>Returns <c>/media/&lt;escaped file&gt;</c>, or <paramref name="fallback"/> when there is no file.</summary>
    public static string For(string? file, string fallback = BossPlaceholder)
    {
        if (string.IsNullOrWhiteSpace(file)) return fallback;

        var cleaned = file.Trim().Replace('\\', '/').TrimStart('/');
        if (cleaned.Length == 0) return fallback;
        if (cleaned.StartsWith("media/", StringComparison.OrdinalIgnoreCase)) cleaned = cleaned[6..];
        if (cleaned.Length == 0) return fallback;

        var parts = cleaned.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => Uri.EscapeDataString(Uri.UnescapeDataString(part)));

        return "/media/" + string.Join('/', parts);
    }

    public static bool Has(string? file) => !string.IsNullOrWhiteSpace(file);

    /// <summary>True when the cached file looks like an animated sprite.</summary>
    public static bool IsAnimated(string? file) =>
        !string.IsNullOrWhiteSpace(file) &&
        (file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) ||
         file.EndsWith(".apng", StringComparison.OrdinalIgnoreCase));
}
