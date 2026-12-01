namespace KnightFight.Api.Models.Responses;

public sealed record EquipmentWinRateDto(
    string ItemName,
    int Appearances,
    int Wins,
    int Draws,
    decimal WinRatePercent);

public sealed record EquipmentStatsResponse(
    IReadOnlyList<EquipmentWinRateDto> Weapons,
    IReadOnlyList<EquipmentWinRateDto> OffhandItems,
    IReadOnlyList<EquipmentWinRateDto> Bonuses);