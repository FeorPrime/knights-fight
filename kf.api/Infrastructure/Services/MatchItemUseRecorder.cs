using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;

namespace KnightFight.Api.Infrastructure.Services;

internal static class MatchItemUseRecorder
{
    public static List<MatchItemUse> CreateFacts(Guid matchId, MatchStateDto state)
    {
        var facts = new List<MatchItemUse>();
        Add(1, state.Fighter1);
        Add(2, state.Fighter2);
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
            foreach (var bonus in fighter.ActiveBonuses.Distinct(StringComparer.Ordinal))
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