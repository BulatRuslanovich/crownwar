using System.Numerics;
using Warcrown.Sim.Buildings;
using Warcrown.Sim.Combat;
using Warcrown.Sim.Core;
using Warcrown.Sim.Units;
using Warcrown.Sim.World;

namespace Warcrown.Sim.Tests;

/// <summary>
/// Balance bench for tuning Data/rules.json (not part of the normal run): equal-gold fights between every pair of
/// fighting units, the worth of monks in a fight, sieges of a tower and a defended castle, and four-bot matches with
/// what they trained. PAIR rows show budget, two rosters with actual costs, the first roster's score
/// from each side, then both durations in seconds. Treat 180s as unresolved. Run with
/// <c>dotnet test tests/Warcrown.Sim.Tests --filter "FullyQualifiedName~BalanceBench" --logger "console;verbosity=detailed"</c>.
/// </summary>
[Explicit("Balance bench: prints tables, run by hand when tuning rules.json")]
public class BalanceBench
{
    private static GameRules Rules() =>
        TestSim.RealRules();

    /// <summary>Gold left standing on side A minus side B after the fight, as a share of the budget (+1: A won untouched).</summary>
    private static (float Score, float Seconds) Fight(GameRules rules, (string Type, int Count)[] a,
        (string Type, int Count)[] b, int budget, string? doctrineA = null, string? doctrineB = null,
        float? defendingSpacing = null)
    {
        // Register two factions without spawning castles or starting troops in the arena.
        var arena = TestMaps.Parse(TestMaps.Field(48, 24)) with
        {
            UnitSpawns = new[] { new UnitSpawn("infantry", 0, default, 0), new UnitSpawn("infantry", 1, default, 0) }
        };
        var sim = new Simulation(arena, rules, MatchSetup.Sandbox);
        sim.GetFaction(0)!.Doctrine = doctrineA;
        sim.GetFaction(1)!.Doctrine = doctrineB;

        void Place(int faction, (string Type, int Count)[] army, Vector2 at, Vector2 toward)
        {
            var kinds = army.SelectMany(p => Enumerable.Repeat(p.Type, p.Count)).ToList();

            if (defendingSpacing is { } spacing && kinds[0] != "dragon")
            {
                // Same ranks in both cases. Let normal automatic targeting take over as dragons approach.
                int rows = (int)Math.Ceiling(Math.Sqrt(kinds.Count));

                for (int i = 0; i < kinds.Count; i++)
                {
                    var offset = new Vector2((i / rows) * Math.Sign(at.X - toward.X), i % rows - (rows - 1) / 2f);
                    sim.SpawnUnit(kinds[i], faction, at + offset * spacing);
                }

                return;
            }

            // Ranged and monks stand behind the melee line.
            kinds = kinds.OrderBy(k => rules.Units.Get(k).IsRanged || rules.Units.Get(k).IsHealer ? 1 : 0).ToList();

            var slots = Formation.ComputeSlots(sim.Map, at, kinds.Count, kinds.Max(k => rules.Units.Get(k).Radius));
            slots = slots.OrderBy(s => Vector2.Distance(s, toward)).ToList();

            var ids = kinds.Select((k, i) => sim.SpawnUnit(k, faction, slots[i]).Id).ToArray();
            sim.Issue(new MoveCommand(faction, ids, toward, MoveMode.AttackMove));
        }

        Place(0, a, new Vector2(16f, 12f), new Vector2(32f, 12f));
        Place(1, b, new Vector2(32f, 12f), new Vector2(16f, 12f));

        int t = 0;

        for (; t < 180 * Simulation.TicksPerSecond && sim.Units.Select(u => u.FactionId).Distinct().Count() > 1; t++)
            sim.Step();
        float Value(int f) => sim.Units.Where(u => u.FactionId == f).Sum(u => u.Type.Cost * (float)u.Health / u.MaxHealth);

        return ((Value(0) - Value(1)) / budget, t / (float)Simulation.TicksPerSecond);
    }

    [Test]
    public void Matchups()
    {
        var rules = Rules();
        var fighters = (from doctrine in rules.Doctrines
                        from unit in rules.Units.All
                        where unit.Id is "infantry" or "archer" or "cavalry" or "crossbowman" or "heavy"
                            or "spearman" or "guard" or "dragon" or "griffin"
                        where unit.Doctrine == null || unit.Doctrine == doctrine.Id
                        select (Doctrine: doctrine.Id, Type: doctrine.Apply(unit))).ToArray();

        foreach (int budget in new[] { 600, 1500 })
        {
            for (int i = 0; i < fighters.Length; i++)
                for (int j = i + 1; j < fighters.Length; j++)
                {
                    var x = fighters[i];
                    var y = fighters[j];
                    int nx = budget / x.Type.Cost, ny = budget / y.Type.Cost;
                    if (nx == 0 || ny == 0)
                        continue;

                    var a = new[] { (x.Type.Id, nx) };
                    var b = new[] { (y.Type.Id, ny) };
                    var left = Fight(rules, a, b, budget, x.Doctrine, y.Doctrine);
                    var right = Fight(rules, b, a, budget, y.Doctrine, x.Doctrine);
                    TestContext.Out.WriteLine(FormattableString.Invariant(
                        $"PAIR {budget} {x.Doctrine}/{x.Type.Id} {nx * x.Type.Cost} {y.Doctrine}/{y.Type.Id} {ny * y.Type.Cost} {left.Score:F3} {-right.Score:F3} {left.Seconds:F2} {right.Seconds:F2}"));
                }
        }
    }

    [Test]
    public void MixedArmies()
    {
        var rules = Rules();
        const int budget = 1500;
        var rosters = new (string Doctrine, (string Type, int Count)[] Army)[]
        {
            ("crown", new[] { ("infantry", 18), ("archer", 10) }),
            ("crown", new[] { ("spearman", 12), ("archer", 11) }),
            ("crown", new[] { ("guard", 9), ("standard", 1), ("archer", 1) }),
            ("fortress", new[] { ("heavy", 6), ("crossbowman", 5) }),
            ("raid", new[] { ("cavalry", 10), ("griffin", 4) }),
            ("crown", new[] { ("infantry", 16), ("archer", 9), ("monk", 2) })
        };
        foreach (var (doctrine, army) in rosters)
        {
            int cost = army.Sum(p => rules.FindDoctrine(doctrine)!.Apply(rules.Units.Get(p.Type)).Cost * p.Count);
            Assert.That(cost, Is.InRange(1450, budget));
            TestContext.Out.WriteLine($"ROSTER {doctrine} {cost} {string.Join(", ", army)}");
        }

        for (int i = 0; i < rosters.Length; i++)
            for (int j = i + 1; j < rosters.Length; j++)
            {
                var a = rosters[i];
                var b = rosters[j];
                var left = Fight(rules, a.Army, b.Army, budget, a.Doctrine, b.Doctrine);
                var right = Fight(rules, b.Army, a.Army, budget, b.Doctrine, a.Doctrine);
                TestContext.Out.WriteLine($"MIX {i + 1}/{j + 1} {left.Score:F3}/{-right.Score:F3} seconds={left.Seconds}/{right.Seconds}");
            }
    }

    [Test]
    public void SiegeEscort()
    {
        var rules = Rules();

        foreach (bool staged in new[] { false, true })
            foreach (bool repair in new[] { false, true })
            {
                var map = TestMaps.Parse(TestMaps.Field(48, 24), "start 34 11") with
                {
                    UnitSpawns = new[] { new UnitSpawn("ram", 1, default, 0) }
                };
                var sim = new Simulation(map, rules, new MatchSetup(1, ShuffleStarts: false));
                sim.GetFaction(1)!.Doctrine = "crown";

                var castle = TestSim.CapitalOf(sim, 0);

                // Both contingents cost 850. Compare a long approach with deployment at the walls.
                int x = staged ? 33 : 10;
                int[] rams = Enumerable.Range(0, 3).Select(i =>
                    sim.SpawnUnit("ram", 1, new Vector2(x, 11 + i)).Id).ToArray();
                int[] escort = Enumerable.Range(0, repair ? 1 : 2).Select(i =>
                    sim.SpawnUnit(repair ? "engineer" : "infantry", 1, new Vector2(x - 1, 12 + i)).Id).ToArray();
                sim.Issue(new AttackCommand(1, rams, castle.Id));
                sim.Issue(new MoveCommand(1, escort, new Vector2(33, 12), MoveMode.AttackMove));

                int healed = 0;

                while (sim.Tick < 180 * Simulation.TicksPerSecond && castle.IsAlive && sim.Units.Any(u => u.FactionId == 1))
                {
                    sim.Step();
                    healed += sim.TakeEvents().OfType<UnitHealed>().Count(e => e.FactionId == 1);
                }

                TestContext.Out.WriteLine($"ESCORT staged={staged} repair={repair} heals={healed} damage={castle.MaxHealth - castle.Health}");
            }
    }

    [Test]
    public void DragonApproach()
    {
        var rules = Rules();
        int dragonCost = rules.FindDoctrine("fortress")!.Apply(rules.Units.Get("dragon")).Cost;

        foreach (int budget in new[] { 600, 1500 })
            foreach (var doctrine in rules.Doctrines)
                foreach (string type in new[] { "archer", "crossbowman" })
                {
                    var unit = rules.Units.Get(type);
                    if (unit.Doctrine != null && unit.Doctrine != doctrine.Id)
                        continue;

                    var defenders = new[] { (type, budget / doctrine.Apply(unit).Cost) };
                    var dragons = new[] { ("dragon", budget / dragonCost) };

                    foreach (float spacing in new[] { Formation.Spacing, 1.65f })
                    {
                        var left = Fight(rules, defenders, dragons, budget, doctrine.Id, "fortress", spacing);
                        var right = Fight(rules, dragons, defenders, budget, "fortress", doctrine.Id, spacing);
                        TestContext.Out.WriteLine(FormattableString.Invariant(
                            $"AIR {budget} {doctrine.Id}/{type} spacing={spacing} defenderScores={left.Score:F3}/{-right.Score:F3} seconds={left.Seconds:F2}/{right.Seconds:F2}"));
                    }
                }
    }

    [Test]
    public void MonksInALongFight()
    {
        var rules = Rules();

        // The same gold: a mixed army with two monks against the same mix without them (spent on more spearmen).
        int monk = rules.Units.Get("monk").Cost, inf = rules.Units.Get("infantry").Cost;
        int extra = (int)MathF.Round(2f * monk / inf);

        foreach (int scale in new[] { 1, 2 })
        {
            var with = new[] { ("infantry", 8 * scale), ("archer", 6 * scale), ("monk", 2 * scale) };
            var without = new[] { ("infantry", (8 + extra) * scale), ("archer", 6 * scale) };
            int budget = (8 * inf + 6 * rules.Units.Get("archer").Cost + 2 * monk) * scale;
            var (score, seconds) = Fight(rules, with, without, budget);
            TestContext.Out.WriteLine($"BAL monks x{scale}: with monks vs without = {score:+0.00;-0.00} after {seconds:0} s");
        }
    }

    [Test]
    public void Sieges()
    {
        var rules = Rules();
        foreach (var (kind, budget) in new[] { ("ram", 750), ("trebuchet", 700), ("infantry", 750), ("heavy", 750) })
        {
            foreach (var target in new[] { "tower", "castle" })
            {
                var sim = new Simulation(TestMaps.Parse(TestMaps.Field(48, 24), "start 34 11"), rules, new MatchSetup(1, ShuffleStarts: false));
                Building aim;

                if (target == "tower")
                {
                    sim.GetFaction(0)!.Treasury.Add(1000);
                    sim.SpawnUnit("infantry", 0, new Vector2(29.5f, 6.5f));
                    sim.Issue(new BuildCommand(0, "tower", new Cell(28, 4)));

                    for (int i = 0; i < 40 * Simulation.TicksPerSecond; i++)
                        sim.Step();
                    foreach (var u in sim.Units.ToList())
                        CombatSystem.ApplyDamage(u, 9999, false, 1);

                    sim.Step();
                    aim = sim.Buildings.Single(b => b.Type.Id == "tower");
                }
                else
                {
                    aim = sim.Buildings.Single(b => b.Type.IsCapital);
                }

                int n = (int)MathF.Round(budget / (float)rules.Units.Get(kind).Cost);
                var slots = Formation.ComputeSlots(sim.Map, new Vector2(10f, 12f), n, 0.45f);
                var ids = slots.Select(s => sim.SpawnUnit(kind, 1, s).Id).ToArray();
                sim.Issue(new AttackCommand(1, ids, aim.Id));

                int t = 0;

                for (; t < 600 * Simulation.TicksPerSecond && aim.IsAlive && sim.Units.Any(u => u.FactionId == 1); t++)
                    sim.Step();

                TestContext.Out.WriteLine($"BAL siege {n} {kind} ({budget} g) vs {target}: {(aim.IsAlive ? $"stands at {aim.Health}/{aim.MaxHealth}" : "falls")} after {t / 20f:0} s, {sim.Units.Count(u => u.FactionId == 1)} left");
            }
        }
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void BotMatches(int seed)
    {
        var rules = Rules();
        var map = TestSim.DefaultMap();
        var sim = new Simulation(map, rules, new MatchSetup(4, seed));
        var difficulties = new[] { Warcrown.Sim.AI.BotDifficulty.Hard, Warcrown.Sim.AI.BotDifficulty.Normal, Warcrown.Sim.AI.BotDifficulty.Normal, Warcrown.Sim.AI.BotDifficulty.Easy };
        var bots = Enumerable.Range(0, 4).Select(i => new Warcrown.Sim.AI.BotBrain(sim, i, difficulties[i], seed * 10 + i)).ToList();
        var recruited = new Dictionary<string, int>();

        for (int t = 0; t < 90 * 60 * Simulation.TicksPerSecond && !sim.IsOver; t++)
        {
            sim.Step();

            foreach (var b in bots)
                b.Update();

            foreach (var e in sim.TakeEvents())
                if (e is UnitRecruited u && sim.GetUnit(u.UnitId) is { } unit)
                    recruited[unit.Type.Id] = recruited.GetValueOrDefault(unit.Type.Id) + 1;
        }

        TestContext.Out.WriteLine($"BAL bots seed {seed}: over={sim.IsOver} at {sim.Tick / 20f / 60f:0.0} min, winner {sim.WinningTeam}; "
            + string.Join(", ", recruited.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value}")));
    }

    /// <summary>
    /// Every defensive building at each level against attackers of each kind worth twice what was spent on it: whether
    /// it stands, and how much gold the attackers lost (the defender's return on the investment).
    /// </summary>
    [Test]
    public void Defences()
    {
        var rules = Rules();
        var attackers = new[] { "infantry", "archer", "cavalry", "crossbowman", "heavy", "ram", "trebuchet" };
        TestContext.Out.WriteLine("BAL defence (attackers worth 2x the building): cells = attackers' gold lost / building's cost, '*' = building fell");
        TestContext.Out.WriteLine("BAL " + "".PadRight(12) + string.Join("", attackers.Select(a => a.PadLeft(12))));

        foreach (var kind in new[] { "tower", "catapult" })
        {
            var type = rules.GetBuildingType(kind);

            for (int tier = 1; tier <= type.MaxTier; tier++)
            {
                int invested = type.Cost;

                for (var t = type; t.Tier < tier; t = t.NextTier!)
                    invested += t.UpgradeCost;

                var cells = attackers.Select(a =>
                {
                    var (lost, fell) = Assault(rules, kind, tier, a, invested * 2);
                    return $"{lost / (float)invested:0.00}{(fell ? "*" : " ")}".PadLeft(12);
                });
                TestContext.Out.WriteLine("BAL " + $"{kind} t{tier}".PadRight(12) + string.Join("", cells));
            }
        }
    }

    private static (int AttackersLost, bool Fell) Assault(GameRules rules, string kind, int tier, string attacker, int budget)
    {
        var sim = new Simulation(TestMaps.Parse(TestMaps.Field(48, 24), "start 2 2"), rules, new MatchSetup(1, ShuffleStarts: false));
        var faction = sim.GetFaction(0)!;
        faction.Treasury.Add(5000);

        var builder = sim.SpawnUnit("infantry", 0, new Vector2(30.5f, 14.5f));
        sim.Issue(new BuildCommand(0, kind, new Cell(30, 11)));

        for (int i = 0; i < 40 * Simulation.TicksPerSecond; i++)
            sim.Step();

        var site = sim.Buildings.Single(b => b.Type.Id == kind);

        while (site.Type.Tier < tier)
        {
            sim.Issue(new UpgradeCommand(0, site.Id));

            for (int i = 0; i < 40 * Simulation.TicksPerSecond; i++)
                sim.Step();
        }

        foreach (var u in sim.Units.ToList())
            CombatSystem.ApplyDamage(u, 9999, false, 1);

        sim.Step();

        var type = rules.Units.Get(attacker);
        int n = Math.Max(1, (int)MathF.Round(budget / (float)type.Cost));
        var slots = Formation.ComputeSlots(sim.Map, new Vector2(14f, 12f), n, 0.45f);
        var ids = slots.Select(p => sim.SpawnUnit(attacker, 1, p).Id).ToArray();
        sim.Issue(new AttackCommand(1, ids, site.Id));

        for (int t = 0; t < 240 * Simulation.TicksPerSecond && site.IsAlive && sim.Units.Any(u => u.FactionId == 1); t++)
            sim.Step();

        int alive = sim.Units.Count(u => u.FactionId == 1);

        return ((n - alive) * type.Cost, !site.IsAlive);
    }
}
