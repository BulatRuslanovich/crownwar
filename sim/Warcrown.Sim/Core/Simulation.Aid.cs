using Warcrown.Sim.Units;

namespace Warcrown.Sim.Core;

public enum AidKind : byte { Transfer, Request, Caravan, Reinforce, Lend, Recall }
public enum AidError { None, NotAllies, InvalidAmount, NoGold, NoSpace, NoRoute, NoTroops, Cooldown }

public sealed record AidCommand(int FactionId, int AllyId, AidKind Kind, int Amount, IReadOnlyList<int> UnitIds)
    : Command(FactionId);

public sealed record AidSent(int FactionId, int AllyId, AidKind Kind, int Amount) : SimEvent(FactionId);
public sealed record AidRejected(int FactionId, AidError Reason) : SimEvent(FactionId);
public sealed record LoanEnded(int FactionId, int AllyId, int Count) : SimEvent(FactionId);
public sealed record CaravanEnded(int FactionId, int AllyId, int Delivered, int RaiderId, int Loot, int Refund)
    : SimEvent(FactionId);

public sealed partial class Simulation
{
    public const int LoanSeconds = 90, RequestInterval = 15, TransferFeePercent = 10;
    public const int MaxShipment = 1000;
    private const int ShipmentTimeout = 180 * TicksPerSecond;

    public bool CanHelp(int sender, int receiver) => sender != receiver
        && GetFaction(sender) is { IsContender: true, IsEliminated: false } a
        && GetFaction(receiver) is { IsContender: true, IsEliminated: false } b && a.Team == b.Team;

    private void ApplyAid(AidCommand order)
    {
        int from = order.FactionId, to = order.AllyId;

        void Reject(AidError error) => _events.Add(new AidRejected(from, error));
        void Accept(int value) => _events.Add(new AidSent(from, to, order.Kind, value));

        if (!CanHelp(from, to))
        {
            Reject(AidError.NotAllies);
            return;
        }

        var sender = GetFaction(from)!;
        var receiver = GetFaction(to)!;
        int amount = order.Amount;

        if (order.Kind is AidKind.Lend or AidKind.Reinforce or AidKind.Recall)
        {
            var troops = order.Kind == AidKind.Recall
                ? _units.Where(u => u.FactionId == from && u.Borrower == to).ToList()
                : OwnLivingUnits(from, order.UnitIds).Where(u => u.FactionId == from && !IsBuilder(u.Id)).ToList();

            if (troops.Count == 0)
            {
                Reject(AidError.NoTroops);
                return;
            }

            if (order.Kind == AidKind.Reinforce)
            {
                if (GetBuilding(receiver.CapitalId) is not { IsComplete: true } target)
                {
                    Reject(AidError.NoRoute);
                    return;
                }

                ApplyMove(new MoveCommand(from, troops.Select(u => u.Id).ToArray(), SpawnPointOf(target), MoveMode.AttackMove));
            }
            else
            {
                foreach (var unit in troops)
                {
                    unit.CompleteOrder();
                    unit.Borrower = order.Kind == AidKind.Lend ? to : -1;
                    unit.LoanEnds = unit.Borrower >= 0 ? Tick + LoanSeconds * TicksPerSecond : 0;
                }
            }

            Accept(troops.Count);

            return;
        }

        if (amount is < 50 or > MaxShipment || amount % 50 != 0)
        {
            Reject(AidError.InvalidAmount);
            return;
        }

        if (order.Kind == AidKind.Request)
        {
            if (sender.NextRequestTick > Tick)
            {
                Reject(AidError.Cooldown);
                return;
            }

            sender.NextRequestTick = Tick + RequestInterval * TicksPerSecond;
            Accept(amount);

            return;
        }

        if (!sender.Treasury.CanAfford(amount))
        {
            Reject(AidError.NoGold);
            return;
        }

        int net = order.Kind == AidKind.Transfer ? amount * (100 - TransferFeePercent) / 100 : amount;

        if (FreeSpace(receiver) < net)
        {
            Reject(AidError.NoSpace);
            return;
        }

        if (order.Kind == AidKind.Transfer)
        {
            sender.Treasury.TrySpend(amount);
            receiver.Treasury.Add(net);
            Accept(net);

            return;
        }

        if (order.Kind != AidKind.Caravan || !Rules.Units.Contains("caravan")
            || GetBuilding(sender.CapitalId) is not { IsComplete: true } origin
            || GetBuilding(receiver.CapitalId) is not { IsComplete: true } destination)
        {
            Reject(AidError.NoRoute);
            return;
        }

        if (sender.NextShipmentTick > Tick)
        {
            Reject(AidError.Cooldown);
            return;
        }

        var type = Rules.Units.Get("caravan");
        var start = SpawnPointOf(origin);
        var end = SpawnPointOf(destination);

        if (_pathfinder.FindPath(start, end, type.Radius) is not { } path)
        {
            Reject(AidError.NoRoute);
            return;
        }

        sender.Treasury.TrySpend(amount);
        sender.NextShipmentTick = Tick + 5 * TicksPerSecond;

        var caravan = SpawnUnit(type, from, start);
        caravan.Cargo = amount;
        caravan.Recipient = to;
        caravan.ShipmentEnds = Tick + ShipmentTimeout;
        caravan.StartMove(UnitOrder.Move, end, path);
        Accept(amount);
    }

    private static int FreeSpace(Faction f) => f.Treasury.Capacity == 0 ? int.MaxValue : f.Treasury.Capacity - f.Treasury.Gold;

    private void UpdateLoans()
    {
        // Notify both players once per returning group. Usually there are no returns on a tick.
        Dictionary<(int Owner, int Ally), int>? returned = null;

        foreach (var u in _units)
        {
            if (u.Borrower < 0 || Tick < u.LoanEnds && CanHelp(u.FactionId, u.Borrower))
                continue;

            returned ??= new();

            var pair = (u.FactionId, u.Borrower);
            returned[pair] = returned.GetValueOrDefault(pair) + 1;
            u.Borrower = -1;
            u.LoanEnds = 0;
            u.CompleteOrder();
        }

        if (returned != null)
            foreach (var (pair, count) in returned)
                _events.Add(new LoanEnded(pair.Owner, pair.Ally, count));
    }

    private void UpdateShipments()
    {
        for (int i = _units.Count - 1; i >= 0; i--)
        {
            var cart = _units[i];
            if (!cart.IsCaravan)
                continue;

            var sender = GetFaction(cart.FactionId)!;
            var receiver = GetFaction(cart.Recipient)!;
            int delivered = 0, loot = 0, refund = 0, raider = -1;

            if (!cart.IsAlive)
            {
                if (GetFaction(cart.KilledByFactionId) is { IsEliminated: false } enemy && AreEnemies(enemy.Id, sender.Id))
                {
                    raider = enemy.Id;
                    loot = Math.Min(FreeSpace(enemy), cart.Cargo / 2);
                    enemy.Treasury.Add(loot);
                }
            }
            else
            {
                if (GetBuilding(receiver.CapitalId) is { IsAlive: true, IsComplete: true } target && Tick < cart.ShipmentEnds)
                {
                    if (target.SurfaceDistance(cart.Position) > 1.5f)
                    {
                        if (cart.State == UnitState.Idle && Tick % TicksPerSecond == 0)
                        {
                            var end = SpawnPointOf(target);
                            if (_pathfinder.FindPath(cart.Position, end, cart.Type.Radius) is { } path)
                                cart.StartMove(UnitOrder.Move, end, path);
                        }
                        continue;
                    }

                    delivered = Math.Min(cart.Cargo, FreeSpace(receiver));
                    receiver.Treasury.Add(delivered);
                }

                refund = Math.Min(cart.Cargo - delivered, FreeSpace(sender));
                sender.Treasury.Add(refund);
                cart.Health = 0;
                _units.RemoveAt(i);
                _entitiesById.Remove(cart.Id);
            }

            _events.Add(new CaravanEnded(sender.Id, receiver.Id, delivered, raider, loot, refund));
        }
    }
}
