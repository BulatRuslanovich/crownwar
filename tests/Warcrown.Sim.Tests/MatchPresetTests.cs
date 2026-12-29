using Warcrown.Sim.Core;
using Warcrown.Sim.World;
using static Warcrown.Sim.Tests.TestSim;

namespace Warcrown.Sim.Tests;

public class MatchPresetTests
{
    private static Simulation Start(MatchOptions options, GameRules? rules = null) =>
        new(DefaultMap(), rules ?? RealRules(), new MatchSetup(2, Teams: [2, 1], Options: options));

    [Test]
    public void EveryAllowedLayoutHasRoomForAllCastles([Values] MatchPreset preset)
    {
        var rules = RealRules();
        var options = new MatchOptions(preset);

        foreach (var mode in Enum.GetValues<MatchMode>())
        {
            if (!options.AllowedIn(mode))
                continue;

            for (int players = mode == MatchMode.Defense ? 1 : 2; players <= 4; players++)
                for (int seed = 0; seed < 10; seed++)
                {
                    var map = MapGenerator.Generate(seed, players, mode, preset);
                    var order = Enumerable.Range(0, players).Reverse().ToArray();
                    var setup = new MatchSetup(players, seed, Teams: [0, 1, 0, 1], Mode: mode, StartOrder: order, Options: options);
                    var sim = new Simulation(map, rules, setup);

                    for (int player = 0; player < players; player++)
                        Assert.That(sim.GetBuilding(sim.GetFaction(player)!.CapitalId)!.Anchor, Is.EqualTo(map.StartPositions[order[player]]),
                            $"{preset} {mode} {players} players, seed {seed}");

                    sim.Step();
                    Assert.That(sim.IsOver, Is.False);
                }
        }
    }

    [Test]
    public void PresetsAreAppliedOnceAndNeverMutateSharedRules()
    {
        var rules = RealRules();
        int gold = rules.StartingGold;
        float day = rules.DaySeconds, night = rules.NightSeconds;
        var dark = Start(new MatchOptions(MatchPreset.DarkAges), rules);
        var blitz = Start(new MatchOptions(MatchPreset.Blitz), rules);
        var grand = Start(new MatchOptions(MatchPreset.GrandWar), rules);
        var sandbox = Start(new MatchOptions(MatchPreset.Sandbox, SandboxGold: 3500, ExtraCap: 60, FreeUpkeep: true), rules);
        var classic = Start(default, rules);
        Assert.That((classic.Rules.DaySeconds, classic.Rules.NightSeconds), Is.EqualTo((day, night)));
        Assert.That(classic.GetFaction(0)!.Treasury.Gold, Is.EqualTo(gold));
        Assert.That((dark.Rules.DaySeconds, dark.Rules.NightSeconds), Is.EqualTo((120f, 300f)));
        Assert.That(blitz.GetFaction(0)!.Treasury.Gold, Is.EqualTo(gold + 300));
        Assert.That(blitz.ConstructionSeconds(rules.GetBuildingType("tower"), 0), Is.EqualTo(21f).Within(0.001));

        foreach (var sim in new[] { classic, blitz })
        {
            int castle = sim.GetFaction(0)!.CapitalId;
            sim.Issue(new RecruitCommand(0, castle, "infantry"));
            sim.Step();

            int ticks = sim.GetBuilding(castle)!.Queue.Single().TotalTicks;
            Assert.That(ticks, Is.EqualTo(Ticks.AtLeastOne(rules.Units.Get("infantry").BuildTime * (sim == blitz ? 0.7f : 1f))));
        }

        Assert.That(grand.GetFaction(0)!.ArmyCap, Is.EqualTo(classic.GetFaction(0)!.ArmyCap + 20));
        Assert.That(sandbox.GetFaction(0)!.Treasury.Gold, Is.EqualTo(3500));
        Assert.That(sandbox.GetFaction(0)!.ArmyCap, Is.EqualTo(classic.GetFaction(0)!.ArmyCap + 60));

        for (int i = 0; i < 10; i++)
            sandbox.SpawnUnit("heavy", 0, new System.Numerics.Vector2(i + 1, 5));

        RunSeconds(sandbox, 2);
        Assert.That(sandbox.GetFaction(0)!.ArmyUpkeepPerMinute, Is.Positive);
        Assert.That(sandbox.GetFaction(0)!.UpkeepPerMinute, Is.Zero);
    }

    [Test]
    public void RoyaleIgnoresTeamsAndRejectsPeace()
    {
        var sim = new Simulation(DefaultMap(), RealRules(), new MatchSetup(2, Teams: [0, 0],
            Options: new MatchOptions(MatchPreset.Royale)));
        Assert.That(sim.AreEnemies(0, 1), Is.True);
        Assert.That(sim.CanHelp(0, 1), Is.False);
        sim.Issue(new ProposePeaceCommand(0, 1));
        sim.Step();
        Assert.That(sim.TakeEvents().OfType<DiplomacyRejected>().Count(), Is.EqualTo(1));
        Assert.That(sim.PeaceOfferSecondsLeft(0, 1), Is.Zero);
    }

    [Test]
    public void SiegeRewardsTheAttackersAndEndsAtFifteenMinutes()
    {
        var siege = Start(new MatchOptions(MatchPreset.Siege));
        var defenders = siege.GetFaction(0)!;
        var attackers = siege.GetFaction(1)!;
        Assert.That(siege.GetBuilding(defenders.CapitalId)!.MaxHealth, Is.EqualTo(siege.Rules.Capital.MaxHealth * 2));
        Assert.That(siege.GetBuilding(attackers.CapitalId)!.MaxHealth, Is.EqualTo(siege.Rules.Capital.MaxHealth));
        Assert.That(attackers.Treasury.Gold, Is.EqualTo(defenders.Treasury.Gold + 400));
        RunTicks(siege, MatchOptions.SiegeSeconds * Simulation.TicksPerSecond - 1);
        Assert.That(siege.IsOver, Is.False);
        Assert.That(siege.SiegeSecondsLeft, Is.EqualTo(1));
        siege.Step();
        Assert.That(siege.IsOver, Is.True);
        Assert.That(siege.WinningTeam, Is.EqualTo(defenders.Team));
    }
}
