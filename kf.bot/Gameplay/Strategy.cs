using System.Text.Json.Serialization;

namespace KnightFight.Bot;

public enum Strategy
{
    Duel,
    Center,
    BonusThenCenter,
    Flank,
    BonusThenDuel,
    Adaptive,
    DecisionTree,
    Dragon,
    [JsonStringEnumMemberName("4ffa")]
    FreeForAll
}
