using System.Collections.Generic;
using Warcrown.Sim.Core;

namespace Warcrown.Net;

public sealed partial class NetMatchDriver
{
    // Commands can sit locally while the adaptive delay shrinks. Use the actual outgoing tick,
    // never a guessed timeout. Removing an order never changes the simulation.
    public sealed class PendingOrder(Command command, int price)
    {
        public Command Command { get; } = command;
        public int Price { get; } = price;
        public int Tick { get; set; }
    }

    private readonly List<PendingOrder> _orders = new();
    public IReadOnlyList<PendingOrder> Orders => _orders;
    private long _reservedGold;
    public int ReservedGold => (int)System.Math.Min(int.MaxValue, _reservedGold);

    public int PendingBuilds(string id)
    {
        int count = 0;

        foreach (var order in _orders)
            if (order.Command is BuildCommand build && build.BuildingTypeId == id)
                count++;

        return count;
    }

    public void QueueLocal(Command command, Simulation sim)
    {
        _peer.QueueLocal(command);
        int price = command switch
        {
            BuildCommand build => sim.BuildCost(sim.Rules.GetBuildingType(build.BuildingTypeId), _localFaction,
                PendingBuilds(build.BuildingTypeId)),
            RecruitCommand train => sim.UnitTypeFor(_localFaction, train.UnitTypeId).Cost,
            UpgradeCommand upgrade => sim.GetBuilding(upgrade.BuildingId)?.Type.UpgradeCost ?? 0,
            AidCommand { Kind: AidKind.Transfer or AidKind.Caravan } aid => aid.Amount,
            _ => 0,
        };
        _reservedGold += price;
        _orders.Add(new PendingOrder(command, price));
    }

    public int PendingRecruits(int id)
    {
        int count = 0;

        foreach (var order in _orders)
            if (order.Command is RecruitCommand c && c.BuildingId == id)
                count++;

        return count;
    }

    private void AssignOrders(int tick)
    {
        for (int i = _orders.Count - 1; i >= 0 && _orders[i].Tick == 0; i--)
            _orders[i].Tick = tick;
    }

    private void RetireOrders(int tick)
    {
        int consumed = 0;

        while (consumed < _orders.Count && _orders[consumed].Tick is > 0 && _orders[consumed].Tick <= tick)
            _reservedGold -= _orders[consumed++].Price;

        if (consumed != 0)
            _orders.RemoveRange(0, consumed);
    }
}
