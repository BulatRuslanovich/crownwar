using System.Numerics;
using Warcrown.Sim.World;

namespace Warcrown.Sim.Units;

/// <summary>
/// Soft body separation: overlapping units are pushed apart a bit every tick.
/// Moving units shove idle ones aside more than the other way round, so a marching group
/// flows through units standing in its way instead of stopping in front of them. Flyers only jostle other flyers: the
/// air and the ground do not push each other.
/// </summary>
internal sealed class UnitCollisions
{
    /// <summary>Fraction of the overlap removed per tick; below 1 to avoid jitter.</summary>
    private const float Stiffness = 0.5f;
    private const float MoverShare = 0.2f;

    private readonly Dictionary<Cell, List<int>> _grid = new();
    private readonly Stack<List<int>> _pool = new();
    private ulong[] _candidates = Array.Empty<ulong>();

    public void Resolve(IReadOnlyList<Unit> units)
    {
        if (units.Count < 96)
        {
            ResolveAllPairs(units);
            return;
        }

        foreach (var bucket in _grid.Values)
        {
            bucket.Clear();
            _pool.Push(bucket);
        }

        _grid.Clear();

        int words = (units.Count + 63) / 64;
        if (_candidates.Length < words)
            _candidates = new ulong[words];

        float radius = 0;

        for (int i = 0; i < units.Count; i++)
        {
            radius = MathF.Max(radius, units[i].Type.Radius);
            Bucket(Cell.FromPosition(units[i].Position)).Add(i);
        }

        int reach = (int)MathF.Ceiling(2 * radius);

        for (int i = 0; i < units.Count; i++)
        {
            var a = units[i];
            var cell = Cell.FromPosition(a.Position);
            Gather(cell, reach, i, words);

            // Visit pairs in exactly the original order. A push can bring a new neighbour into
            // range, so refresh the remaining candidates whenever a crosses a tile boundary.
            for (int word = i / 64; word < words; word++)
            {
                while (_candidates[word] != 0)
                {
                    int j = word * 64 + BitOperations.TrailingZeroCount(_candidates[word]);
                    _candidates[word] &= _candidates[word] - 1;

                    var b = units[j];
                    var previous = b.Position;
                    if (!Separate(a, b))
                        continue;

                    var from = Cell.FromPosition(previous);
                    var to = Cell.FromPosition(b.Position);

                    if (from != to)
                    {
                        _grid[from].Remove(j);
                        Bucket(to).Add(j);
                    }

                    // Later outer iterations never query index i, so only b needs reindexing.
                    var next = Cell.FromPosition(a.Position);

                    if (next != cell)
                    {
                        cell = next;
                        Gather(cell, reach, j, words);
                    }
                }
            }
        }
    }

    private List<int> Bucket(Cell cell)
    {
        if (!_grid.TryGetValue(cell, out var bucket))
            _grid[cell] = bucket = _pool.Count > 0 ? _pool.Pop() : new List<int>();
        return bucket;
    }

    private void Gather(Cell center, int reach, int after, int words)
    {
        Array.Clear(_candidates, 0, words);

        for (int y = center.Y - reach; y <= center.Y + reach; y++)
            for (int x = center.X - reach; x <= center.X + reach; x++)
                if (_grid.TryGetValue(new Cell(x, y), out var bucket))
                    foreach (int index in bucket)
                        if (index > after)
                            _candidates[index / 64] |= 1UL << (index % 64);
    }

    internal static void ResolveAllPairs(IReadOnlyList<Unit> units)
    {
        for (int i = 0; i < units.Count; i++)
            for (int j = i + 1; j < units.Count; j++)
                Separate(units[i], units[j]);
    }

    private static bool Separate(Unit a, Unit b)
    {
        if (a.Type.IsFlying != b.Type.IsFlying)
            return false;

        float minDist = a.Type.Radius + b.Type.Radius;
        Vector2 delta = b.Position - a.Position;
        float distSq = delta.LengthSquared();
        if (distSq >= minDist * minDist)
            return false;

        float dist = MathF.Sqrt(distSq);
        Vector2 normal = dist > 1e-5f ? delta / dist : FallbackDirection(a.Id, b.Id);
        float push = (minDist - dist) * Stiffness;

        bool aMoving = a.State == UnitState.Moving, bMoving = b.State == UnitState.Moving;
        float aShare = aMoving == bMoving ? 0.5f : aMoving ? MoverShare : 1f - MoverShare;
        a.Position -= normal * (push * aShare);
        b.Position += normal * (push * (1f - aShare));

        return true;
    }

    /// <summary>Deterministic direction for two units at exactly the same point.</summary>
    private static Vector2 FallbackDirection(int idA, int idB)
    {
        float angle = (idA * 0.618034f + idB * 0.414214f) * MathF.Tau;
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }
}
