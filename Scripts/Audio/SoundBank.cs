using System;
using System.Collections.Generic;
using Godot;

namespace Warcrown.Audio;

public enum Sound
{
    Hooves,
    Deflection,
    SwordHit,
    ArrowShot,
    ArrowHit,
    BuildingHit,

    /// <summary>A catapult's arm swings: a wooden creak, a whoosh and a thump.</summary>
    CatapultShot,

    /// <summary>A catapult's stone comes down: a heavy thud with grit.</summary>
    StoneImpact,
    UnitDeath,
    BuildingDestroyed,
    BuildingPlaced,
    BuildingCompleted,
    UnitReady,
    Alert,
    Victory,
    Defeat,

    /// <summary>"Can't do that": a refused order (no gold, a blocked site, a full army).</summary>
    Deny,

    /// <summary>A soft acknowledgement of an order.</summary>
    Order,

    /// <summary>Coins clinking: gold taken from a fallen enemy building.</summary>
    Coin,

    /// <summary>A low war horn, two long notes: a wave of the horde is coming (Defense).</summary>
    Horn,

    /// <summary>A bright little fanfare: one of yours earned a veteran's rank.</summary>
    Promotion,

    /// <summary>A dragon breathes: a low growl swelling into a roaring rush of flame.</summary>
    DragonFire,

    /// <summary>Fire bursting over the ground: a soft thump and crackling.</summary>
    FireBurst,
}

/// <summary>Recorded effects and instrumental cues owned by one match.</summary>
public sealed partial class SoundBank : IDisposable
{
    public const string Bus = "Sounds";

    private readonly Dictionary<Sound, AudioStreamWav[]> _takes = new();
    private readonly Dictionary<Sound, int> _last = new();
    private readonly Random _random = new();

    public SoundBank()
    {
        foreach (var sound in Enum.GetValues<Sound>())
        {
            int count = sound switch
            {
                Sound.SwordHit or Sound.ArrowShot or Sound.ArrowHit => 4,
                Sound.BuildingHit or Sound.UnitDeath => 3,
                Sound.CatapultShot or Sound.StoneImpact or Sound.FireBurst => 2,
                _ => 1,
            };
            var takes = new AudioStreamWav[count];

            for (int i = 0; i < count; i++)
                takes[i] = sound is Sound.Hooves or Sound.Deflection ? Percussion(sound) : Load(Name(sound, i));

            _takes.Add(sound, takes);
        }
    }

    private static string Name(Sound sound, int index) => index == 0 ? sound.ToString() : $"{sound}_{index + 1}";

    // Match and backdrop lifetimes may overlap. Give each its own disposable streams.
    private static AudioStreamWav Load(string name) =>
        ResourceLoader.Load<AudioStreamWav>($"res://Assets/Sounds/{name}.wav", cacheMode: ResourceLoader.CacheMode.Ignore)
        ?? throw new InvalidOperationException($"Missing sound recording: {name}");

    public static AudioStreamWav UiClick() => Load("UiClick");
    public static AudioStreamWav UiHover() => Load("UiHover");

    /// <summary>Choose a different performance from the previous hit without touching simulation RNG.</summary>
    public AudioStreamWav Next(Sound sound)
    {
        var takes = _takes[sound];
        if (takes.Length == 1)
            return takes[0];

        int index = _last.TryGetValue(sound, out int last)
            ? (last + 1 + _random.Next(takes.Length - 1)) % takes.Length
            : _random.Next(takes.Length);
        _last[sound] = index;

        return takes[index];
    }

    public static void ExportAll(string directory)
    {
        void Save(string name, AudioStreamWav recording)
        {
            var error = recording.SaveToWav(System.IO.Path.Combine(directory, name + ".wav"));
            GD.Print($"{name}: {error}");
        }

        using var bank = new SoundBank();
        foreach (var (sound, takes) in bank._takes)
            for (int i = 0; i < takes.Length; i++)
                Save(Name(sound, i), takes[i]);
        using var click = UiClick();
        using var hover = UiHover();
        Save(nameof(UiClick), click);
        Save(nameof(UiHover), hover);
    }

    public void Dispose()
    {
        foreach (var takes in _takes.Values)
            foreach (var take in takes)
                take.Dispose();

        _takes.Clear();
    }
}
