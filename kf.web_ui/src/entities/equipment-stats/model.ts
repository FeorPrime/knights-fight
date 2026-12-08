export type EquipmentWinRate = {
    itemName: string;
    appearances: number;
    wins: number;
    draws: number;
    winRatePercent: number;
    losses?: number;
    trend?: { date: string; appearances: number; winRatePercent: number | null }[] | null;
};

export type EquipmentStats = {
    weapons: EquipmentWinRate[];
    offhandItems: EquipmentWinRate[];
    bonuses: EquipmentWinRate[];
};
