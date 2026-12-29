using System.Numerics;
using Warcrown.Sim.World;

namespace Warcrown.Sim.Units;

/// <summary>
/// Spreads a group around a point: slots lie on a lattice centered on the point and are taken
/// in order of walking distance from it, so a group never gets slots across a river or wall.
/// </summary>
public static class Formation
{
    /// <summary>Distance between neighbouring slots, in tiles.</summary>
    public const float Spacing = 0.75f;

    /// <summary>
    /// Returns <paramref name="count"/> points near <paramref name="target"/>, closest first.
    /// The target must be on a walkable cell. Points keep <paramref name="clearance"/> from blocked cells
    /// when possible; in a space too cramped for everyone, slots are reused.
    /// </summary>
    public static List<Vector2> ComputeSlots(TileGrid map, Vector2 target, int count, float clearance)
    {
        var slots = new List<Vector2>(count);
        if (count <= 0)
            return slots;

        var goal = Cell.FromPosition(target);
        if (!map.IsWalkable(goal))
            throw new ArgumentException($"Formation target {target} is not walkable.", nameof(target));

        float spacing = MathF.Max(Spacing, 2 * clearance);
        var cells = NearestCells(map, goal, cellsWanted: (int)MathF.Ceiling(count * spacing * spacing * 2f) + 9);

        var candidates = Scratch.Candidates;
        candidates.Clear();
        foreach (var (cell, walkDistance) in cells)
        {
            int i0 = (int)MathF.Ceiling((cell.X - target.X) / spacing);
            int i1 = (int)MathF.Floor((cell.X + 1 - target.X) / spacing - 1e-4f);
            int j0 = (int)MathF.Ceiling((cell.Y - target.Y) / spacing);
            int j1 = (int)MathF.Floor((cell.Y + 1 - target.Y) / spacing - 1e-4f);

            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    var p = new Vector2(target.X + i * spacing, target.Y + j * spacing);
                    if (Cell.FromPosition(p) != cell || !map.HasClearance(p, clearance))
                        continue;

                    // Walking distance decides the ring; straight distance orders points inside one cell.
                    candidates.Add((p, walkDistance + 0.01f * Vector2.Distance(p, target)));
                }
            }
        }

        if (candidates.Count < count && cells.Count > candidates.Count)
        {
            // A lattice can miss a whole narrow passage. Use a single grid so slots stay separated.
            candidates.Clear();
            foreach (var (cell, walkDistance) in cells)
                candidates.Add((cell.Center, walkDistance));
        }

        candidates.Sort((a, b) => a.Key.CompareTo(b.Key));

        for (int k = 0; k < count; k++)
            slots.Add(candidates[k % candidates.Count].Point);

        return slots;
    }

    /// <summary>
    /// Slots for flyers: the lattice around <paramref name="target"/>, closest first, regardless of the ground below
    /// (at an edge, spread inward from the target). <paramref name="spacing"/>
    /// is at least <see cref="Spacing"/>, more for big bodies.
    /// </summary>
    public static List<Vector2> ComputeAirSlots(TileGrid map, Vector2 target, int count, float spacing)
    {
        spacing = MathF.Max(Spacing, spacing);
        var slots = new List<Vector2>(count);
        target = Flight.Clamp(map, target);

        var min = Flight.Clamp(map, Vector2.Zero);
        var max = Flight.Clamp(map, new Vector2(map.Width, map.Height));
        int left = (int)((target.X - min.X) / spacing);
        int right = (int)((max.X - target.X) / spacing);
        int up = (int)((target.Y - min.Y) / spacing);
        int down = (int)((max.Y - target.Y) / spacing);
        var candidates = Scratch.Candidates;

        // Grow the disk on thin maps. Never clamp individual slots onto the same boundary point.
        for (int reach = (int)MathF.Ceiling(MathF.Sqrt(count)) + 1; ; reach *= 2)
        {
            candidates.Clear();

            for (int j = -Math.Min(up, reach); j <= Math.Min(down, reach); j++)
                for (int i = -Math.Min(left, reach); i <= Math.Min(right, reach); i++)
                {
                    float distanceSquared = (float)i * i + (float)j * j;
                    if (distanceSquared <= (float)reach * reach)
                        candidates.Add((target + new Vector2(i, j) * spacing, distanceSquared));
                }

            if (candidates.Count >= count || candidates.Count == (left + right + 1) * (up + down + 1))
                break;
        }

        candidates.Sort((a, b) =>
        {
            int byDistance = a.Key.CompareTo(b.Key);
            if (byDistance != 0)
                return byDistance;

            int byRow = a.Point.Y.CompareTo(b.Point.Y);

            return byRow != 0 ? byRow : a.Point.X.CompareTo(b.Point.X);
        });

        for (int k = 0; k < count; k++)
            slots.Add(candidates[k % candidates.Count].Point);

        return slots;
    }

    /// <summary>
    /// Dijkstra from <paramref name="goal"/> (8 directions, no corner cutting) until enough cells are settled.
    /// The list returned is scratch space, valid until the next call.
    /// </summary>
    private static List<(Cell Cell, float Distance)> NearestCells(TileGrid map, Cell goal, int cellsWanted)
    {
        var scratch = Scratch;
        var result = scratch.Result;
        var best = scratch.Best;
        var settled = scratch.Settled;
        var open = scratch.Open;
        result.Clear();
        best.Clear();
        settled.Clear();
        open.Clear();
        best[goal] = 0f;
        open.Enqueue(goal, 0f);

        while (result.Count < cellsWanted && open.TryDequeue(out var cell, out float dist))
        {
            if (!settled.Add(cell))
                continue;

            result.Add((cell, dist));

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;

                    var next = new Cell(cell.X + dx, cell.Y + dy);
                    if (!map.IsWalkable(next) || settled.Contains(next))
                        continue;

                    bool diagonal = dx != 0 && dy != 0;
                    if (diagonal && (!map.IsWalkable(cell.X + dx, cell.Y) || !map.IsWalkable(cell.X, cell.Y + dy)))
                        continue;

                    float d = dist + (diagonal ? Pathfinder.DiagonalCost : 1f);
                    if (best.TryGetValue(next, out float known) && known <= d)
                        continue;

                    best[next] = d;
                    open.Enqueue(next, d);
                }
            }
        }

        return result;
    }

    /// <summary>Search buffers reused between calls (every recruit and every move order lays out slots).</summary>
    private sealed class Buffers
    {
        public readonly List<(Cell, float)> Result = new();
        public readonly Dictionary<Cell, float> Best = new();
        public readonly HashSet<Cell> Settled = new();
        public readonly PriorityQueue<Cell, float> Open = new();
        public readonly List<(Vector2 Point, float Key)> Candidates = new();
    }

    [ThreadStatic] private static Buffers? _scratch;

    private static Buffers Scratch => _scratch ??= new Buffers();
}
