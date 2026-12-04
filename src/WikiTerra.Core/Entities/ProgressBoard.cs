namespace WikiTerra.Core.Entities;

/// <summary>
/// A player's boss checklist, keyed by an anonymous browser token stored in a cookie.
/// </summary>
public sealed class ProgressBoard
{
    public int Id { get; set; }
    public string Token { get; set; } = "";
    public string? DisplayName { get; set; }
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public ICollection<ProgressEntry> Entries { get; set; } = [];
}

public sealed class ProgressEntry
{
    public int Id { get; set; }
    public int ProgressBoardId { get; set; }
    public ProgressBoard Board { get; set; } = null!;
    public string BossSlug { get; set; } = "";
    public bool Defeated { get; set; }
    public int? Deaths { get; set; }
    public string? Notes { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
