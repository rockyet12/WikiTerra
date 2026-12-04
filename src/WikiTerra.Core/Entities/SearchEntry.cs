using WikiTerra.Core.Primitives;

namespace WikiTerra.Core.Entities;

/// <summary>
/// Denormalized row backing the site-wide search. Rebuilt by the importer.
/// </summary>
public sealed class SearchEntry
{
    public long Id { get; set; }
    public SearchEntityKind Kind { get; set; }
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Subtitle { get; set; }
    public string? ImageFile { get; set; }
    public string Keywords { get; set; } = "";
    public string Body { get; set; } = "";
}
