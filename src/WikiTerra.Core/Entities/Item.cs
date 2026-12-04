namespace WikiTerra.Core.Entities;

public sealed class Item
{
    public int Id { get; set; }
    public int? ItemId { get; set; }
    public string Name { get; set; } = "";
    public string? InternalName { get; set; }
    public string? ImageFile { get; set; }
    public string? Type { get; set; }
    public string? DamageType { get; set; }
    public int? Damage { get; set; }
    public int? Defense { get; set; }
    public int? Rarity { get; set; }
    public int? StackSize { get; set; }
    public string? Tooltip { get; set; }
    public string? BuyPrice { get; set; }
    public string? SellPrice { get; set; }
    public int? UseTime { get; set; }
    public bool IsHardmode { get; set; }
    public bool Translated { get; set; }
}
