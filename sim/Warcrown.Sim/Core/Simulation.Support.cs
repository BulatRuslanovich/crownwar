using System.Numerics;
using Warcrown.Sim.Units;

namespace Warcrown.Sim.Core;

public sealed partial class Simulation
{
    // One banner at most. A bonus shortens the *next* attack cycle and never resets an active cooldown.
    private void UpdateArmySupport()
    {
        foreach (var unit in _units)
            unit.CooldownPercent = 100 + (GetFaction(unit.FactionId)?.MoralePenalty ?? 0);

        foreach (var unit in _units)
        {
            if (unit.Type.BannerRadius > 0)
            {
                float radiusSq = unit.Type.BannerRadius * unit.Type.BannerRadius;
                int boosted = 90 + (GetFaction(unit.FactionId)?.MoralePenalty ?? 0);

                foreach (var ally in _units)
                    if (ally.FactionId == unit.FactionId && Vector2.DistanceSquared(ally.Position, unit.Position) <= radiusSq)
                        ally.CooldownPercent = boosted;
            }

            if (unit.Type.Repair > 0 && unit.Order != UnitOrder.Move && (Tick + unit.Id) % TicksPerSecond == 0)
                RepairNearby(unit);
        }
    }

    private void RepairNearby(Unit engineer)
    {
        Entity? target = null;
        float nearest = 2.5f;

        void Consider(Entity other)
        {
            if (!other.IsAlive || other.Health >= other.MaxHealth ||
                GetFaction(other.FactionId)?.Team != GetFaction(engineer.FactionId)?.Team)
                return;

            float distance = other.SurfaceDistance(engineer.Position);
            if (distance > nearest)
                return;

            target = other;
            nearest = distance;
        }

        foreach (var building in _buildings)
            if (building.IsComplete)
                Consider(building);

        foreach (var unit in _units)
            if (unit.Type.IsSiege)
                Consider(unit);

        if (target == null)
            return;

        int amount = Math.Min(engineer.Type.Repair, target.MaxHealth - target.Health);
        target.Health += amount;
        _events.Add(new UnitHealed(engineer.FactionId, engineer.Id, target.Id, amount, target.Position));
    }
}
