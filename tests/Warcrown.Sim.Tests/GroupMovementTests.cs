using System.Numerics;
using Warcrown.Sim.Core;
using Warcrown.Sim.Units;
using Warcrown.Sim.World;

namespace Warcrown.Sim.Tests;

public class GroupMovementTests
{
    /// <summary>A river crossed by a single one-tile bridge.</summary>
    private static readonly string[] BridgeMap =
    {
        "........~.........",
        "........~.........",
        "........~.........",
        "........~.........",
        "........=.........",
        "........~.........",
        "........~.........",
        "........~.........",
        "........~.........",
    };

    private static void RunSeconds(Simulation sim, float seconds, Action? afterTick = null)
    {
        for (int i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            sim.Step();
            afterTick?.Invoke();
        }
    }

    private static int[] AllIds(Simulation sim) => sim.Units.Select(u => u.Id).ToArray();

    [TestCase(120, false, false)]
    [TestCase(60, true, false)]
    [TestCase(60, false, true)]
    public void LargeGroupsFinishCrossingNarrowBridge(int size, bool twoWay, bool fight)
    {
        var rows = Enumerable.Range(0, 25).Select(y =>
            new string('.', 20) + (y == 12 ? "===" : "~~~") + new string('.', 20)).ToArray();
        var spawns = new List<string> { $"unit infantry 0 9 12 {size}" };
        if (twoWay)
            spawns.Add($"unit infantry 0 33 12 {size}");

        var sim = new Simulation(TestMaps.Parse(rows, spawns.ToArray()), TestMaps.Rules, MatchSetup.Sandbox);
        var eastbound = sim.Units.Where(u => u.Position.X < 20).ToArray();
        var westbound = sim.Units.Where(u => u.Position.X >= 23).ToArray();
        Assert.That(eastbound.Length, Is.EqualTo(size));
        Assert.That(westbound.Length, Is.EqualTo(twoWay ? size : 0));

        var enemy = fight ? sim.SpawnUnit("dummy", 1, new Vector2(23.5f, 12.5f)) : null;
        sim.Issue(new MoveCommand(0, eastbound.Select(u => u.Id).ToArray(), new Vector2(33.5f, 12.5f),
            fight ? MoveMode.AttackMove : MoveMode.Move));

        if (twoWay)
            sim.Issue(new MoveCommand(0, westbound.Select(u => u.Id).ToArray(), new Vector2(9.5f, 12.5f)));

        RunSeconds(sim, 60f, () =>
        {
            foreach (var unit in sim.Units)
                if (!sim.Map.IsWalkable(Cell.FromPosition(unit.Position)))
                    Assert.Fail($"Unit {unit.Id} left walkable ground at tick {sim.Tick}");
        });

        if (enemy != null)
            Assert.That(enemy.IsAlive, Is.False);

        Assert.That(eastbound.Count(u => u.Position.X < 23) + westbound.Count(u => u.Position.X >= 20),
            Is.Zero, "failed crossings");
        Assert.That(sim.Units.Count(u => u.LastOrder == MoveOrderResult.Blocked), Is.Zero);
        Assert.That(sim.Units.All(u => u.Order == UnitOrder.None), Is.True);
    }

    [Test]
    public void MapSpawnPlacesGroupWithoutOverlap()
    {
        var sim = new Simulation(TestMaps.Parse(BridgeMap, "unit infantry 0 3 4 20"), TestMaps.Rules, MatchSetup.Sandbox);

        Assert.That(sim.Units, Has.Count.EqualTo(20));
        AssertNoOverlap(sim, tolerance: 1e-3f);
    }

    [Test]
    public void GroupCrossesOneTileBridgeAndSpreadsAtTarget()
    {
        var sim = new Simulation(TestMaps.Parse(BridgeMap, "unit infantry 0 3 4 20"), TestMaps.Rules, MatchSetup.Sandbox);
        var target = new Vector2(13.5f, 4.5f);

        sim.Issue(new MoveCommand(0, AllIds(sim), target));
        RunSeconds(sim, 40f, () =>
        {
            foreach (var unit in sim.Units)
                Assert.That(sim.Map.IsWalkable(Cell.FromPosition(unit.Position)), Is.True,
                    $"tick {sim.Tick}: unit {unit.Id} at {unit.Position} is on a blocked tile");
        });

        foreach (var unit in sim.Units)
        {
            Assert.That(unit.State, Is.EqualTo(UnitState.Idle), $"unit {unit.Id} still moving");
            Assert.That(unit.LastOrder, Is.EqualTo(MoveOrderResult.Accepted), $"unit {unit.Id}");
            Assert.That(unit.Position.X, Is.GreaterThan(9f), $"unit {unit.Id} did not cross");
            Assert.That(Vector2.Distance(unit.Position, target), Is.LessThan(4f), $"unit {unit.Id} too far from target");
        }

        AssertNoOverlap(sim, tolerance: 0.1f);
    }

    [Test]
    public void OverlappingUnitsArePushedApart()
    {
        var sim = new Simulation(TestMaps.Parse(BridgeMap), TestMaps.Rules, MatchSetup.Sandbox);
        var a = sim.SpawnUnit("infantry", 0, new Vector2(3.5f, 3.5f));
        var b = sim.SpawnUnit("infantry", 0, new Vector2(3.5f, 3.5f));

        RunSeconds(sim, 1f);

        Assert.That(Vector2.Distance(a.Position, b.Position), Is.EqualTo(0.6f).Within(0.01f));
    }

    [Test]
    public void UnitsAreKeptOffWallsAndMapEdge()
    {
        var sim = new Simulation(TestMaps.Parse(BridgeMap), TestMaps.Rules, MatchSetup.Sandbox);
        var edge = sim.SpawnUnit("infantry", 0, new Vector2(0.05f, 3.5f));
        var shore = sim.SpawnUnit("infantry", 0, new Vector2(7.9f, 1.5f));

        sim.Step();

        Assert.That(edge.Position.X, Is.EqualTo(0.3f).Within(1e-4f));
        Assert.That(shore.Position.X, Is.EqualTo(7.7f).Within(1e-4f));
    }

    [Test]
    public void DuplicateIdsInCommandAreHandledOnce()
    {
        var sim = new Simulation(TestMaps.Parse(BridgeMap, "unit infantry 0 3 4"), TestMaps.Rules, MatchSetup.Sandbox);
        int id = sim.Units[0].Id;
        var target = new Vector2(5.5f, 4.5f);

        sim.Issue(new MoveCommand(0, new[] { id, id, id }, target));
        RunSeconds(sim, 3f);

        Assert.That(Vector2.Distance(sim.Units[0].Position, target), Is.LessThan(1e-3f));
    }

    private static void AssertNoOverlap(Simulation sim, float tolerance)
    {
        var units = sim.Units;

        for (int i = 0; i < units.Count; i++)
        {
            for (int j = i + 1; j < units.Count; j++)
            {
                float minDist = units[i].Type.Radius + units[j].Type.Radius - tolerance;
                Assert.That(Vector2.Distance(units[i].Position, units[j].Position), Is.GreaterThanOrEqualTo(minDist),
                    $"units {units[i].Id} and {units[j].Id} overlap");
            }
        }
    }
}
