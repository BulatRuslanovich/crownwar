using Warcrown.Sim.AI;
using Warcrown.Sim.Core;
using Warcrown.Sim.World;

namespace Warcrown.Sim.Tests;

/// <summary>Same difficulty, paired maps. Only the doctrine order changes between the two games of a pair.</summary>
[Explicit("Paired bot duels for tuning the shipped doctrines")]
[Category("Balance")]
public class DoctrineReport
{
    [Test]
    public void PairedDuels()
    {
        var rules = TestSim.RealRules();
        foreach (var a in rules.Doctrines)
        foreach (var b in rules.Doctrines.Where(d => string.CompareOrdinal(a.Id, d.Id) < 0))
        {
            int winsA = 0, winsB = 0, unfinished = 0, bothChosen = 0, firstMineLost = 0, lostMatch = 0;
            var durations = new List<float>();
            for (int seed = 1; seed <= 16; seed++)
            for (int swap = 0; swap < 2; swap++)
            {
                var sim = new Simulation(MapGenerator.Generate(seed, 2), rules, new MatchSetup(2, seed));
                var bots = Enumerable.Range(0, 2).Select(i => new BotBrain(sim, i, BotDifficulty.Hard, seed * 31 + i)
                {
                    CommandSink = cmd => sim.Issue(cmd is ChooseDoctrineCommand
                        ? new ChooseDoctrineCommand(i, i == swap ? a.Id : b.Id) : cmd)
                }).ToList();
                int mineLostBy = -1;
                while (!sim.IsOver && sim.Tick < 40 * 60 * Simulation.TicksPerSecond)
                {
                    TestSim.StepWithBots(sim, bots);
                    foreach (var e in sim.TakeEvents())
                        if (mineLostBy < 0 && e is BuildingDestroyed { BuildingTypeId: "mine" } mine &&
                            sim.Tick < 240 * Simulation.TicksPerSecond)
                            mineLostBy = mine.FactionId;
                }
                if (sim.Factions.All(f => f.Doctrine != null)) bothChosen++;
                if (sim.WinningTeam < 0) unfinished++;
                else if (sim.WinningTeam == swap) winsA++;
                else winsB++;
                if (mineLostBy >= 0 && sim.WinningTeam >= 0)
                {
                    firstMineLost++;
                    if (mineLostBy != sim.WinningTeam) lostMatch++;
                }
                durations.Add(sim.Tick / (60f * Simulation.TicksPerSecond));
            }
            durations.Sort();
            TestContext.Out.WriteLine($"DUEL {a.Id} {winsA} / {b.Id} {winsB}, no winner {unfinished}, " +
                $"both chosen {bothChosen}/{durations.Count}, median {(durations[15] + durations[16]) / 2:0.0} min, " +
                $"first mine lost before dusk & defeated {lostMatch}/{firstMineLost}");
        }
    }
}
