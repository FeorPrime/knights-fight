export type EquipmentWinRate = {
    itemName: string;
    appearances: number;
    wins: number;
    draws: number;
    winRatePercent: number;
};

export type EquipmentStats = {
    weapons: EquipmentWinRate[];
    offhandItems: EquipmentWinRate[];
    bonuses: EquipmentWinRate[];
};