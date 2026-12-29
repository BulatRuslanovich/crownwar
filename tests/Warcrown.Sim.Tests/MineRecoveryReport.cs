using Warcrown.Sim.AI;
using Warcrown.Sim.Combat;
using Warcrown.Sim.Core;
using Warcrown.Sim.World;

namespace Warcrown.Sim.Tests;

/// <summary>Replay both sides of each opening with and without a single mine loss, without an invading army.</summary>
[Explicit("Paired economic interventions on generated maps")]
[Category("Balance")]
public class MineRecoveryReport
{
    private const int Second = Simulation.TicksPerSecond;
    private const int Opening = 120 * Second;
    private record Result(int Winner, ulong OpeningHash, int Recovery, int FullYield, int Loot, int MoraleTicks);

    private static Result? Play(GameRules rules, int seed, int victim = -1, bool raid = false)
    {
        var sim = new Simulation(MapGenerator.Generate(seed, 2), rules, new MatchSetup(2, seed));
        var bots = Enumerable.Range(0, 2).Select(i => new BotBrain(sim, i, BotDifficulty.Hard, seed * 31 + i)).ToArray();

        while (sim.Tick < Opening && !sim.IsOver)
        {
            TestSim.StepWithBots(sim, bots);
            if (sim.TakeEvents().Any(e => e is BuildingDestroyed { BuildingTypeId: "mine" }))
                return null;
        }

        var mines = sim.Buildings.Where(b => b.Type.IsMine && b.IsComplete && b.Income > 0).ToArray();
        if (sim.IsOver || !mines.Any(b => b.FactionId == 0) || !mines.Any(b => b.FactionId == 1))
            return null;

        ulong hash = sim.ComputeChecksum();
        var mine = mines.First(b => b.FactionId == Math.Max(0, victim));
        int originalYield = mine.Income;
        if (victim >= 0)
            CombatSystem.ApplyDamage(mine, mine.Health, false, raid ? 1 - victim : -1);

        int recovery = -1, fullYield = -1, loot = 0, morale = 0;

        while (!sim.IsOver && sim.Tick < 40 * 60 * Second)
        {
            TestSim.StepWithBots(sim, bots);

            foreach (var e in sim.TakeEvents())
                if (sim.Tick == Opening + 1 && e is GoldLooted gold && gold.Position == mine.Position)
                    loot += gold.Amount;

            if (victim < 0)
                continue;

            if (sim.GetFaction(victim)!.MoralePenalty > 0)
                morale++;

            if (fullYield < 0 && mine.Deposit!.MineId != 0 &&
                sim.GetBuilding(mine.Deposit.MineId) is { IsComplete: true, Income: > 0 } rebuilt &&
                rebuilt.FactionId == victim)
            {
                if (recovery < 0)
                    recovery = sim.Tick - Opening;
                if (rebuilt.Income >= originalYield)
                    fullYield = sim.Tick - Opening;
            }
        }

        return new Result(sim.WinningTeam, hash, recovery, fullYield, loot, morale);
    }

    [Test]
    public void PairedMineLoss()
    {
        var rules = TestSim.RealRules();
        var pairs = new List<(int Victim, int Baseline, Result Loss, Result Raid)>();

        for (int seed = 1; seed <= 32; seed++)
        {
            var control = Play(rules, seed);
            if (control == null)
                continue;

            for (int victim = 0; victim < 2; victim++)
            {
                var loss = Play(rules, seed, victim)!;
                var raid = Play(rules, seed, victim, true)!;
                Assert.That(loss.OpeningHash, Is.EqualTo(control.OpeningHash));
                Assert.That(raid.OpeningHash, Is.EqualTo(control.OpeningHash));
                Assert.That(loss.Loot, Is.Zero);
                Assert.That(raid.Loot, Is.Positive);
                pairs.Add((victim, control.Winner, loss, raid));
            }
        }

        Assert.That(pairs, Is.Not.Empty);

        foreach (bool raid in new[] { false, true })
        {
            var runs = pairs.Select(p => (p.Victim, p.Baseline, Result: raid ? p.Raid : p.Loss)).ToList();
            var times = runs.Where(p => p.Result.Recovery >= 0).Select(p => p.Result.Recovery / (double)Second).Order().ToArray();
            double median = times.Length == 0 ? double.NaN : (times[(times.Length - 1) / 2] + times[times.Length / 2]) / 2;
            TestContext.Out.WriteLine($"MINE raid={raid} n={runs.Count} controlWins={runs.Count(p => p.Baseline == p.Victim)} " +
                $"wins={runs.Count(p => p.Result.Winner == p.Victim)} draws={runs.Count(p => p.Result.Winner < 0)} " +
                $"winToLoss={runs.Count(p => p.Baseline == p.Victim && p.Result.Winner == 1 - p.Victim)} " +
                $"lossToWin={runs.Count(p => p.Baseline == 1 - p.Victim && p.Result.Winner == p.Victim)} " +
                $"rebuilt={times.Length} medianSec={median:F1} meanLoot={runs.Average(p => p.Result.Loot):F1} " +
                $"fullYieldIn60s={runs.Count(p => p.Result.FullYield is >= 0 and <= 60 * Second)} " +
                $"moralePenalty={runs.Count(p => p.Result.MoraleTicks > 0)}");
        }
    }
}
