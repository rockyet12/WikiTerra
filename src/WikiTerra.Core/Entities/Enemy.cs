namespace WikiTerra.Core.Entities;

public sealed class Enemy
{
    public int Id { get; set; }
    public int? NpcId { get; set; }
    public string Name { get; set; } = "";
    public string? ImageFile { get; set; }
    public string? Types { get; set; }
    public string? Environment { get; set; }
    public string? Ai { get; set; }
    public double? Life { get; set; }
    public double? Damage { get; set; }
    public double? Defense { get; set; }
    public string? Knockback { get; set; }
    public string? Money { get; set; }
    public string? Immunities { get; set; }
    public bool IsBoss { get; set; }
    public bool Translated { get; set; }
    public bool TranslatedExtra { get; set; }
}
