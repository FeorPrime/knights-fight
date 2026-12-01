namespace KnightFight.Api.Models.Entities;

public enum MatchItemCategory
{
    Weapon,
    Offhand,
    Bonus
}

public sealed class MatchItemUse
{
    public Guid MatchId { get; set; }
    public int FighterSlot { get; set; }
    public MatchItemCategory Category { get; set; }
    public required string ItemName { get; set; }
}