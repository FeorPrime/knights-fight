using Kf.Sdk;

namespace KnightFight.Bot;

public static class StrategyChooser
{
    public static Strategy Choose(MatchState state, Fighter me, Fighter enemy)
    {
        var distance = Math.Abs(me.Position.X - enemy.Position.X) + Math.Abs(me.Position.Y - enemy.Position.Y);
        var valuableBonus = state.Bonuses.Any(b => !b.IsCollected && !b.IsDestroyed &&
            b.Position.X > state.BoundsMin.X && b.Position.X < state.BoundsMax.X &&
            b.Position.Y > state.BoundsMin.Y && b.Position.Y < state.BoundsMax.Y &&
            (b.Type is BonusType.Ring or BonusType.Bolt ||
             b.Type == BonusType.Heart && me.HitPoints <= enemy.HitPoints) &&
            Math.Abs(b.Position.X - me.Position.X) + Math.Abs(b.Position.Y - me.Position.Y) <= 5);
        if (valuableBonus && distance > 3)
            return Strategy.BonusThenCenter;
        if (me.OffhandItem == OffhandItem.Hammer && distance <= 2)
            return Strategy.Center;
        if (me.MainWeapon == MainWeapon.Bow)
            return Strategy.Center;
        if (me.MainWeapon == MainWeapon.Sword && me.OffhandItem == OffhandItem.GrapplingHook &&
            enemy.MainWeapon == MainWeapon.Bow)
            return Strategy.Duel;
        if (enemy.MainWeapon == MainWeapon.Bow && me.MainWeapon == MainWeapon.Spear &&
            enemy.OffhandItem != OffhandItem.Hammer)
            return Strategy.Duel;
        if (enemy.MainWeapon == MainWeapon.Spear || enemy.OffhandItem is OffhandItem.Shield or OffhandItem.Hammer)
            return Strategy.Flank;
        return Strategy.Center;
    }
}
