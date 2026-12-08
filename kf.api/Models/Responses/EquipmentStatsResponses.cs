namespace KnightFight.Api.Models.Responses;

public sealed record StatsRange(DateTime? Start, DateTime End, DateTime? FirstRecordedDate);
public sealed record ResultTrendPoint(DateTime Date, int Wins, int Losses, int Draws);
public sealed record ItemTrendPoint(DateTime Date, int Appearances, decimal? WinRatePercent);

public sealed record EquipmentWinRateDto(
    string ItemName,
    int Appearances,
    int Wins,
    int Draws,
    decimal WinRatePercent,
    IReadOnlyList<ItemTrendPoint>? Trend = null)
{
    public int Losses => Appearances - Wins - Draws;
}

public sealed record EquipmentStatsResponse(
    IReadOnlyList<EquipmentWinRateDto> Weapons,
    IReadOnlyList<EquipmentWinRateDto> OffhandItems,
    IReadOnlyList<EquipmentWinRateDto> Bonuses,
    StatsRange? Period = null);
