using System.Numerics;
using Warcrown.Sim.Units;

namespace Warcrown.Sim.Tests;

public class UnitCollisionTests
{
    [TestCase(96, 3)]
    [TestCase(129, 1)]
    [TestCase(800, 16)]
    public void SpatialGridMatchesPairOrderAcrossTicks(int count, int spread)
    {
        var random = new Random(73);
        var types = TestSim.RealRules().Units.All.ToArray();
        var actual = new List<Unit>();
        var expected = new List<Unit>();

        for (int i = 0; i < count; i++)
        {
            // Coincident units, both sides of tile boundaries, flyers and moving troops.
            var p = i % 9 == 0 ? Vector2.Zero :
                new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * spread;

            foreach (var army in new[] { actual, expected })
            {
                var unit = new Unit(i + 1, types[i % types.Length], i % 2, p);
                if (i % 3 == 0)
                    unit.StartMove(UnitOrder.Move, Vector2.One, new List<Vector2> { Vector2.One });
                army.Add(unit);
            }
        }

        var collisions = new UnitCollisions();

        for (int tick = 0; tick < 12; tick++)
        {
            collisions.Resolve(actual);
            UnitCollisions.ResolveAllPairs(expected);
            Assert.That(actual.Select(u => u.Position), Is.EqualTo(expected.Select(u => u.Position)), $"tick {tick}");

            if (tick == 5)
            {
                actual.RemoveRange(0, count / 3);
                expected.RemoveRange(0, count / 3);
            }
        }
    }
}
