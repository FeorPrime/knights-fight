using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;

namespace KnightFight.Api.Infrastructure.Services;

internal static class MatchItemUseRecorder
{
    public static List<MatchItemUse> CreateFacts(Guid matchId, MatchStateDto state, IEnumerable<MatchEventFrameDto> turns)
    {
        var pickups = (
            from turn in turns
            from pickup in turn.Events
            where pickup.EventType == "BonusCollected"
            from bonus in turn.State.Bonuses
            where bonus.IsCollected && bonus.Position == pickup.Position
            select (pickup, bonus)).ToLookup(entry => entry.pickup.SubjectId);
        var facts = new List<MatchItemUse>();
        var fighters = state.Fighters ?? [state.Fighter1, state.Fighter2];
        for (var index = 0; index < fighters.Count; index++) Add(index + 1, fighters[index]);
        return facts;

        void Add(int fighterSlot, FighterStateDto fighter)
        {
            facts.Add(new MatchItemUse
            {
                MatchId = matchId,
                FighterSlot = fighterSlot,
                Category = MatchItemCategory.Weapon,
                ItemName = fighter.MainWeapon
            });
            facts.Add(new MatchItemUse
            {
                MatchId = matchId,
                FighterSlot = fighterSlot,
                Category = MatchItemCategory.Offhand,
                ItemName = fighter.OffhandItem
            });
            foreach (var bonus in fighter.ActiveBonuses.Union(
                pickups[fighter.Id]
                    .Where(entry => entry.pickup.Description == $"{fighter.Name} picked up {entry.bonus.Type}")
                    .Select(entry => entry.bonus.Type),
                StringComparer.Ordinal))
            {
                facts.Add(new MatchItemUse
                {
                    MatchId = matchId,
                    FighterSlot = fighterSlot,
                    Category = MatchItemCategory.Bonus,
                    ItemName = bonus
                });
            }
        }
    }
}
