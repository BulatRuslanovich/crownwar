using Warcrown.Sim.World;

namespace Warcrown.Sim.Tests;

public class CellFrontierTests
{
    [Test]
    public void ReplaysUseTheSameCellOrderEvenWhenDistancesTie()
    {
        var random = new Random(23);
        var original = new PriorityQueue<int, float>();
        var frontier = new CellFrontier();

        for (int pass = 0; pass < 3; pass++)
        {
            // Leave entries behind when a path reaches its goal early, then start a new search.
            original.Clear();
            frontier.Clear();
            Assert.That(frontier.TryDequeue(out _), Is.False);

            for (int cell = 0; cell < 1000; cell++)
            {
                float cost = random.Next(16);
                original.Enqueue(cell, cost);
                frontier.Enqueue(cell, cost);

                if (cell % 3 == 0)
                    CompareNext();
            }

            while (original.Count > pass)
                CompareNext();
        }

        void CompareNext()
        {
            Assert.That(frontier.TryDequeue(out int actual), Is.True);
            Assert.That(actual, Is.EqualTo(original.Dequeue()));
        }
    }
}
