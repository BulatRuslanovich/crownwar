namespace Warcrown.Sim.Core;

public enum MatchPreset : byte { Classic, Blitz, GrandWar, DarkAges, Royale, Siege, Sandbox }

/// <summary>Sent once in the lobby and retained by the start record, including saves and rejoins.</summary>
public readonly record struct MatchOptions(MatchPreset Preset = MatchPreset.Classic, bool HideStarts = false,
    int SandboxGold = 0, byte ExtraCap = 0, bool FreeUpkeep = false)
{
    public const int SiegeSeconds = 15 * 60;
    public bool Diplomacy => Preset is not (MatchPreset.Royale or MatchPreset.Siege);
    public bool Valid => Enum.IsDefined(Preset) && SandboxGold is >= 0 and <= 5000 && ExtraCap <= 100;

    public bool AllowedIn(MatchMode mode) => Valid && (mode == MatchMode.Versus || Diplomacy);

    public int InitialGold(int normal) => Preset switch
    {
        MatchPreset.Blitz => normal + 300,
        MatchPreset.Sandbox => SandboxGold,
        _ => normal,
    };

    public int InitialCap => Preset switch
    {
        MatchPreset.GrandWar => 20,
        MatchPreset.Sandbox => ExtraCap,
        _ => 0,
    };

    public bool NoWages => Preset == MatchPreset.Sandbox && FreeUpkeep;
    public float BuildTimeScale => Preset == MatchPreset.Blitz ? 0.7f : 1f;
}
