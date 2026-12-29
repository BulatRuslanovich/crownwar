using Godot;

namespace Warcrown.Net;

/// <summary>
/// Identifies a build for network play: lockstep needs every machine to run the same code and the
/// same rules, so the version string includes a hash of the rules file. Maps are generated from the
/// match seed by code, so the code version (<see cref="Number"/>) covers them.
/// </summary>
public static class GameVersion
{
    public static string Number { get; } = ProjectSettings.GetSetting("application/config/version").AsString();

    // Transport changes do not invalidate deterministic match saves.
    public static string Network => Current + "/3";

    // Duel forts now occupy opposite sides of the map for the same seed.
    private const int SimulationRevision = 4;
    private static string? _current;
    public static string Current => _current ??= $"{Number}+{DataHash():x8}.sim{SimulationRevision}";

    // 1.3 adds a second transport. Its simulation and replay format are unchanged from 1.2.0.
    public static bool CanLoad(string version) =>
        version == Current || Number == "1.3.0" && version == "1.2.0" + Current[Number.Length..];

    private static uint DataHash()
    {
        uint hash = 2166136261;

        foreach (byte value in FileAccess.GetFileAsBytes("res://Data/rules.json"))
        {
            hash ^= value;
            hash *= 16777619;
        }

        return hash;
    }
}
