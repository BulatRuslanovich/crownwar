using System.Numerics;
using Warcrown.Sim.Combat;
using Warcrown.Sim.Core;
using Warcrown.Sim.Net;
using Warcrown.Sim.Units;
using Warcrown.Sim.World;
using static Warcrown.Sim.Tests.TestSim;

namespace Warcrown.Sim.Tests;

public class KingdomTests
{
    private static Simulation Teams(int yield = 5) => new(
        TestMaps.Parse(TestMaps.Field(64, 30), "start 2 2", "start 25 2", "start 55 20", $"gold 6 6 {yield}"),
        RealRules(), new MatchSetup(3, ShuffleStarts: false, Teams: [0, 0, 1]));

    private static AidCommand Aid(AidKind kind, int to = 1, int value = 100, params int[] ids) => new(0, to, kind, value, ids);

    [Test]
    public void AttackLocksDemolitionAndRefundReflectsActualDamage()
    {
        var sim = Teams();
        sim.Issue(new BuildCommand(0, "mine", new Cell(6, 6)));
        sim.Step();

        var mine = sim.Buildings.Single(b => b.Type.IsMine);
        Assert.That(sim.CanDemolish(0, mine.Id, out int cancel), Is.EqualTo(DemolishError.None));
        Assert.That(cancel, Is.EqualTo(75));
        RunSeconds(sim, 11);
        CombatSystem.ApplyDamage(mine, 225, false, 2);
        sim.Issue(new DemolishCommand(0, mine.Id));
        sim.Step();
        Assert.That(sim.TakeEvents().OfType<DemolishRejected>().Single().Reason, Is.EqualTo(DemolishError.UnderAttack));
        RunTicks(sim, 238);
        Assert.That(sim.CanDemolish(0, mine.Id, out _), Is.EqualTo(DemolishError.UnderAttack));
        sim.Step();
        Assert.That(sim.CanDemolish(0, mine.Id, out int refund), Is.EqualTo(DemolishError.None));
        Assert.That(refund, Is.EqualTo(15));
    }

    [TestCase(1, 19)]
    [TestCase(3, 25)]
    [TestCase(5, 25)]
    [TestCase(10, 25)]
    public void RaidTakesOnlyTheCappedShare(int yield, int expected)
    {
        var sim = Teams(yield);
        sim.Issue(new BuildCommand(0, "mine", new Cell(6, 6)));
        RunSeconds(sim, 10);

        var mine = sim.Buildings.Single(b => b.Type.IsMine);
        int reserve = mine.Deposit!.Reserve;
        CombatSystem.ApplyDamage(mine, 9999, false, 2);
        sim.Step();
        Assert.That(sim.TakeEvents().OfType<GoldLooted>().Single().Amount, Is.EqualTo(30 + expected));
        Assert.That(mine.Deposit.Reserve, Is.EqualTo(reserve - expected));
    }

    [Test]
    public void ArrearsDoNotPunishSavingOrAnEmptyTreasuryAloneAndRecoverGradually()
    {
        var sim = Teams();
        var faction = sim.GetFaction(0)!;
        faction.Treasury.TrySpend(200);
        RunSeconds(sim, 31);
        Assert.That(faction.UnpaidTicks, Is.Zero);

        for (int i = 0; i < 15; i++)
            sim.SpawnUnit("heavy", 0, new Vector2(10 + i, 12));

        faction.Treasury.TrySpend(faction.Treasury.Gold);
        RunSeconds(sim, 29);
        Assert.That(faction.MoralePenalty, Is.Zero);
        RunSeconds(sim, 1);
        Assert.That(faction.MoralePenalty, Is.EqualTo(5));
        RunSeconds(sim, 30);
        Assert.That(faction.MoralePenalty, Is.EqualTo(10));
        RunSeconds(sim, 60);
        Assert.That(faction.MoralePenalty, Is.EqualTo(15));
        faction.Treasury.Add(2000);
        RunSeconds(sim, 29);
        Assert.That(faction.MoralePenalty, Is.EqualTo(10));
        RunSeconds(sim, 31);
        Assert.That(faction.MoralePenalty, Is.Zero);
    }

    [Test]
    public void CrownConstructionSupportAndTrainingAreDistinct()
    {
        var sim = Teams();
        sim.GetFaction(0)!.Doctrine = "crown";
        Assert.That(sim.ConstructionSeconds(sim.Rules.GetBuildingType("tower"), 0), Is.EqualTo(30 / 1.15f));
        Assert.That(sim.UnitTypeFor(0, "infantry").Upkeep, Is.EqualTo(11));

        var ram = sim.SpawnUnit("ram", 0, new Vector2(13, 9));
        CombatSystem.ApplyDamage(ram, 50, false, 2);
        sim.SpawnUnit("engineer", 0, new Vector2(14, 9));
        sim.SpawnUnit("standard", 0, new Vector2(12, 9));
        sim.SpawnUnit("standard", 0, new Vector2(12, 10));
        RunSeconds(sim, 1);
        Assert.That(ram.Health, Is.EqualTo(ram.MaxHealth - 38));
        Assert.That(ram.CooldownPercent, Is.EqualTo(90), "banners do not stack");
        Assert.That(sim.Rules.Capital.Recruits, Does.Contain("guard").And.Contain("spearman"));
    }

    [Test]
    public void TransfersAndRequestsAreLimitedToActualPlayersOnTheSameTeam()
    {
        var sim = Teams();
        sim.Issue(Aid(AidKind.Transfer, 2));
        sim.Issue(Aid(AidKind.Transfer, 0));
        sim.Issue(Aid(AidKind.Transfer, 1, -100));
        sim.Issue(Aid(AidKind.Transfer, 1, 1000));
        sim.Issue(Aid(AidKind.Transfer));
        sim.Issue(Aid(AidKind.Request));
        sim.Issue(Aid(AidKind.Request));
        sim.Step();

        var events = sim.TakeEvents();
        Assert.That(events.OfType<AidRejected>().Select(e => e.Reason), Is.EqualTo(new[] {
            AidError.NotAllies, AidError.NotAllies, AidError.InvalidAmount, AidError.NoGold, AidError.Cooldown }));
        Assert.That(sim.GetFaction(0)!.Treasury.Gold, Is.EqualTo(100));
        Assert.That(sim.GetFaction(1)!.Treasury.Gold, Is.EqualTo(290));
        sim.GetFaction(1)!.Treasury.Add(5000);
        sim.Issue(Aid(AidKind.Transfer));
        sim.Step();
        Assert.That(sim.TakeEvents().OfType<AidRejected>().Single().Reason, Is.EqualTo(AidError.NoSpace));
        Assert.That(sim.GetFaction(0)!.Treasury.Gold, Is.EqualTo(100));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AShipmentCanArriveOrBeIntercepted(bool intercept)
    {
        var sim = Teams();
        sim.Issue(Aid(AidKind.Caravan));
        sim.Step();

        var cart = sim.Units.Single(u => u.IsCaravan);
        Assert.That(cart.ControlledBy(0), Is.False);
        Assert.That(sim.GetFaction(0)!.Population, Is.EqualTo(4));

        if (intercept)
            CombatSystem.ApplyDamage(cart, 200, false, 2);

        RunSeconds(sim, 12);

        var end = sim.TakeEvents().OfType<CaravanEnded>().Single();
        Assert.That(end.Delivered, Is.EqualTo(intercept ? 0 : 100));
        Assert.That(end.Loot, Is.EqualTo(intercept ? 50 : 0));
        Assert.That(sim.GetUnit(cart.Id), Is.Null);
    }

    [Test]
    public void ALoanExpiresWithoutMovingUpkeepOrOwnership()
    {
        var sim = Teams();
        var soldier = sim.Units.First(u => u.FactionId == 0);
        var second = sim.Units.Last(u => u.FactionId == 0);
        sim.Issue(Aid(AidKind.Lend, 1, 0, soldier.Id, soldier.Id, second.Id));
        sim.Issue(new MoveCommand(0, [soldier.Id], new Vector2(16, 5), MoveMode.Move));
        sim.Step();
        Assert.That(soldier.ControlledBy(0), Is.False);
        Assert.That(soldier.Destination, Is.Null);
        Assert.That(soldier.FactionId, Is.Zero);
        sim.Issue(new MoveCommand(1, [soldier.Id], new Vector2(16, 5), MoveMode.Move));
        sim.Step();
        Assert.That(soldier.Destination, Is.Not.Null);
        RunSeconds(sim, Simulation.LoanSeconds);
        Assert.That(soldier.ControlledBy(0), Is.True);
        Assert.That(soldier.ControlledBy(1), Is.False);
        Assert.That(second.ControlledBy(0), Is.True);
        Assert.That(sim.TakeEvents().OfType<LoanEnded>().Single(), Is.EqualTo(new LoanEnded(0, 1, 2)));
    }

    [Test]
    public void JointConstructionIsFasterOnlyForDefences()
    {
        var sim = Teams();
        sim.GetFaction(0)!.Treasury.Add(500);

        var anchor = new Cell(28, 7);
        Assert.That(sim.CanBuild(0, "tower", anchor), Is.EqualTo(BuildError.None));
        Assert.That(sim.CanBuild(0, "barracks", anchor), Is.EqualTo(BuildError.NoUnitsNearby));
        sim.SpawnUnit("infantry", 0, new Vector2(30, 7));
        sim.Issue(new BuildCommand(0, "tower", anchor));
        RunSeconds(sim, 25);
        Assert.That(sim.Buildings.Single(b => b.Type.Id == "tower").IsComplete, Is.True);
    }

    [Test]
    public void DestroyingAnUnfinishedMineNeverRaidsTheDeposit()
    {
        var sim = Teams();
        sim.Issue(new BuildCommand(0, "mine", new Cell(6, 6)));
        sim.Step();

        var mine = sim.Buildings.Single(b => b.Type.IsMine);
        Assert.That(mine.IsComplete, Is.False);

        int reserve = mine.Deposit!.Reserve;
        CombatSystem.ApplyDamage(mine, 9999, false, 2);
        sim.Step();
        Assert.That(sim.TakeEvents().OfType<GoldLooted>().Single().Amount, Is.EqualTo(30));
        Assert.That(mine.Deposit.Reserve, Is.EqualTo(reserve));
        Assert.That(mine.Deposit.MineId, Is.Zero);
    }

    [Test]
    public void RepeatedAttacksExtendTheDemolitionLockFromTheLastHit()
    {
        var sim = Teams();
        sim.Issue(new BuildCommand(0, "mine", new Cell(6, 6)));
        RunSeconds(sim, 11);

        var mine = sim.Buildings.Single(b => b.Type.IsMine);
        CombatSystem.ApplyDamage(mine, 30, false, 2);
        RunSeconds(sim, 9);
        CombatSystem.ApplyDamage(mine, 45, false, 2);
        RunSeconds(sim, 11);
        Assert.That(sim.CanDemolish(0, mine.Id, out _), Is.EqualTo(DemolishError.UnderAttack));
        RunSeconds(sim, 1);
        Assert.That(sim.CanDemolish(0, mine.Id, out int refund), Is.EqualTo(DemolishError.None));
        Assert.That(refund, Is.EqualTo(25));
    }

    [Test]
    public void RequestsCanBeRenewedAfterTheCooldownWithoutChargingAnAlly()
    {
        var sim = Teams();
        sim.Issue(Aid(AidKind.Request));
        sim.Step();

        int gold = sim.GetFaction(1)!.Treasury.Gold;
        RunTicks(sim, Simulation.RequestInterval * Simulation.TicksPerSecond - 2);
        sim.Issue(Aid(AidKind.Request));
        sim.Step();
        sim.Issue(Aid(AidKind.Request));
        sim.Step();

        var events = sim.TakeEvents();
        Assert.That(events.OfType<AidSent>().Count(), Is.EqualTo(2));
        Assert.That(events.OfType<AidRejected>().Single().Reason, Is.EqualTo(AidError.Cooldown));
        Assert.That(sim.GetFaction(1)!.Treasury.Gold, Is.GreaterThanOrEqualTo(gold));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ShipmentsRefundUndeliverableCargo(bool destroyedCastle)
    {
        var sim = Teams();
        sim.Issue(Aid(AidKind.Caravan));
        sim.Issue(Aid(AidKind.Caravan));
        sim.Step();
        Assert.That(sim.Units.Count(u => u.IsCaravan), Is.EqualTo(1));

        var receiver = sim.GetFaction(1)!;

        if (destroyedCastle)
            CombatSystem.ApplyDamage(sim.GetBuilding(receiver.CapitalId)!, 99999, false, 2);
        else
            receiver.Treasury.Add(5000);

        RunSeconds(sim, 12);

        var events = sim.TakeEvents();
        Assert.That(events.OfType<AidRejected>().Single().Reason, Is.EqualTo(AidError.Cooldown));

        var end = events.OfType<CaravanEnded>().Single();
        Assert.That((end.Delivered, end.Loot, end.Refund), Is.EqualTo((0, 0, 100)));
        Assert.That(sim.Units.Any(u => u.IsCaravan), Is.False);
    }

    [Test]
    public void ReinforcementKeepsControlAndRecallTakesItBackEvenBeforeExpiry()
    {
        var sim = Teams();
        var soldier = sim.Units.First(u => u.FactionId == 0);
        var ally = sim.Units.First(u => u.FactionId == 1);
        sim.Issue(Aid(AidKind.Reinforce, 1, 0, ally.Id, soldier.Id, soldier.Id));
        sim.Step();
        Assert.That(soldier.Order, Is.EqualTo(UnitOrder.AttackMove));
        Assert.That(soldier.ControlledBy(0), Is.True);
        Assert.That(ally.Destination, Is.Null);
        Assert.That(sim.TakeEvents().OfType<AidSent>().Single().Amount, Is.EqualTo(1));
        sim.Issue(Aid(AidKind.Lend, 1, 0, soldier.Id));
        sim.Issue(new AidCommand(1, 0, AidKind.Lend, 0, [soldier.Id]));
        sim.Step();
        Assert.That(sim.TakeEvents().OfType<AidRejected>().Single().Reason, Is.EqualTo(AidError.NoTroops));
        Assert.That(soldier.ControlledBy(1), Is.True);
        sim.Issue(Aid(AidKind.Recall, 1, 0));
        sim.Issue(new MoveCommand(1, [soldier.Id], new Vector2(30, 8), MoveMode.Move));
        sim.Step();
        Assert.That(soldier.ControlledBy(0), Is.True);
        Assert.That(soldier.Destination, Is.Null);
        Assert.That(soldier.LoanEnds, Is.Zero);
    }

    [Test]
    public void OrdersAndShipmentsReplayAcrossTheWire()
    {
        var a = Teams();
        var b = Teams();
        int id = a.Units.First().Id;
        var orders = new InputMessage(1, [Aid(AidKind.Lend, 1, 0, id), Aid(AidKind.Caravan)]);

        foreach (var cmd in orders.Commands)
            a.Issue(cmd);
        foreach (var cmd in ((InputMessage)NetCodec.Decode(NetCodec.Encode(orders))).Commands)
            b.Issue(cmd);

        for (int t = 0; t < 300; t++)
        {
            a.Step();
            b.Step();
            Assert.That(a.ComputeChecksum(), Is.EqualTo(b.ComputeChecksum()));
        }
    }
}
