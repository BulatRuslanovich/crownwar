using System.Runtime.CompilerServices;

namespace Warcrown.Sim.World;

/// <summary>
/// A reusable frontier for A* and route fields. Priorities are finite distances.
/// Keep the four-way heap and tie order of the original PriorityQueue for saved games.
/// The search must be fast from its first call, even before tiered compilation warms up.
/// </summary>
internal sealed class CellFrontier
{
    private (int Cell, float Cost)[] _heap = new (int, float)[128];
    private int _count;

    public void Clear() => _count = 0;

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Enqueue(int cell, float cost)
    {
        if (_count == _heap.Length)
            Array.Resize(ref _heap, _heap.Length * 2);

        int node = _count++;

        while (node > 0)
        {
            int parent = (node - 1) / 4;
            if (_heap[parent].Cost <= cost)
                break;

            _heap[node] = _heap[parent];
            node = parent;
        }

        _heap[node] = (cell, cost);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public bool TryDequeue(out int cell)
    {
        if (_count == 0)
        {
            cell = -1;
            return false;
        }

        cell = _heap[0].Cell;

        var last = _heap[--_count];
        int node = 0;

        for (int first = 1; first < _count; first = node * 4 + 1)
        {
            int best = first;
            int end = Math.Min(first + 4, _count);

            for (int i = first + 1; i < end; i++)
            {
                if (_heap[i].Cost < _heap[best].Cost)
                    best = i;
            }

            if (last.Cost <= _heap[best].Cost)
                break;

            _heap[node] = _heap[best];
            node = best;
        }

        _heap[node] = last;

        return true;
    }
}
