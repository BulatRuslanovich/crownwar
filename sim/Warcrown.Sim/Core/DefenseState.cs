using System.Numerics;

namespace Warcrown.Sim.Core;

/// <summary>
/// Citadel ownership, wave timing and the team's score. Only the simulation advances the waves.
/// </summary>
public sealed class DefenseState
{
    internal DefenseState(int players, int garrisonFactionId, int hordeFactionId, int citadelId, int firstWaveTick, int seed)
    {
        Players = players;
        GarrisonFactionId = garrisonFactionId;
        HordeFactionId = hordeFactionId;
        CitadelId = citadelId;
        NextWaveTick = firstWaveTick;
        Rng = new Random(seed ^ 0x5EED);
    }

    /// <summary>Player factions are 0 .. Players − 1.</summary>
    public int Players { get; }
    public int GarrisonFactionId { get; }
    public int HordeFactionId { get; }
    public int CitadelId { get; }

    /// <summary>One-based wave number. Zero until the horde first appears.</summary>
    public int WavesLaunched { get; internal set; }

    /// <summary>The team scores a point when the last unit in a wave falls.</summary>
    public int WavesCleared { get; internal set; }

    public int NextWaveTick { get; internal set; }

    /// <summary>Where the next wave will come from, once it has been announced; empty before that.</summary>
    public IReadOnlyList<Vector2> IncomingFrom => Incoming;

    public bool IsPlayer(int factionId) => factionId >= 0 && factionId < Players;

    internal readonly List<Vector2> Incoming = new();
    internal readonly Random Rng;
    internal readonly SortedDictionary<int, int> AliveInWave = new();
    internal readonly Dictionary<int, int> WaveOfUnit = new();
    internal int CitadelComponent;
}
