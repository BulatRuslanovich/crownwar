using System.Collections.Generic;
using Godot;
using Warcrown.Core;
using Warcrown.Sim.Core;
using SimVector2 = System.Numerics.Vector2;

namespace Warcrown.Audio;

/// <summary>
/// Turns simulation events into sounds. World sounds play positionally and only near the screen;
/// each sound has a minimum interval so a big battle stays a battle, not white noise.
/// Uses a fixed set of players instead of one node per sound.
/// </summary>
public partial class MatchSounds : Node
{
    private const int WorldVoices = 12;

    /// <summary>World sounds further than this from the screen edge (pixels) are skipped.</summary>
    private const float AudibleMargin = 160f;

    private static readonly Dictionary<Sound, double> MinInterval = new()
    {
        [Sound.Alert] = 2.5,
        [Sound.SwordHit] = 0.09,
        [Sound.Hooves] = 0.32,
        [Sound.Deflection] = 0.17,
        [Sound.StoneImpact] = 0.08,
        [Sound.CatapultShot] = 0.09,
        [Sound.DragonFire] = 0.15,
        [Sound.FireBurst] = 0.1,
        [Sound.ArrowShot] = 0.14,
        [Sound.ArrowHit] = 0.1,
        [Sound.BuildingHit] = 0.12,
        [Sound.UnitDeath] = 0.1,
        [Sound.UnitReady] = 0.6,
        [Sound.Deny] = 0.25,
        [Sound.Order] = 0.08,
        [Sound.Promotion] = 0.3,
    };

    private readonly List<AudioStreamPlayer2D> _world = new();
    private readonly Dictionary<Sound, double> _lastPlayed = new();

    /// <summary>A few interface voices in turn, so a new sound does not cut off the one before it.</summary>
    private readonly List<AudioStreamPlayer> _ui = new();
    private int _nextUi;
    private const int UiVoices = 3;
    private MatchController _match = null!;
    private int _nextVoice;
    private SoundBank? _bank;

    public void Initialize(MatchController match)
    {
        _match = match;

        for (int i = 0; i < WorldVoices; i++)
        {
            var player = new AudioStreamPlayer2D { MaxDistance = 1400f, Attenuation = 1.5f, Bus = SoundBank.Bus };
            AddChild(player);
            _world.Add(player);
        }

        // Without a display (automated runs) nothing is heard: skip audio entirely.
        if (DisplayServer.GetName() != "headless")
            _bank = new SoundBank();

        for (int i = 0; i < UiVoices; i++)
        {
            var voice = new AudioStreamPlayer { Bus = SoundBank.Bus };
            AddChild(voice);
            _ui.Add(voice);
        }
    }

    public void OnSimEvent(SimEvent e)
    {
        int player = _match.LocalFactionId;

        switch (e)
        {
            case SplashLanded splash:
                PlayAt(splash.Fire ? Sound.FireBurst : Sound.StoneImpact, splash.Position, 0f);
                break;

            case AttackLanded { Splash: true }:
                break; // the stone's own thud covers everyone it hit

            case StoneLanded stoneHit:
                PlayAt(Sound.StoneImpact, stoneHit.Position, -3f);
                break;

            case AttackLanded { Glanced: true } glanced:
                PlayAt(Sound.Deflection, glanced.Position, -10f);
                break;

            case AttackLanded hit:
                bool building = _match.Sim.GetBuilding(hit.TargetId) != null;
                bool ram = !hit.Ranged && _match.Sim.GetUnit(hit.AttackerId)?.Type.Id == "ram";
                PlayAt(ram || building ? Sound.BuildingHit : hit.Ranged ? Sound.ArrowHit : Sound.SwordHit, hit.Position,
                    ram ? -2 : -6, pitch: ram ? 0.78f : 1f);
                break;

            case ProjectileFired { Fire: true } breath:
                PlayAt(Sound.DragonFire, breath.Position, -3f);
                break;

            case ProjectileFired { Splash: true } stone:
                PlayAt(Sound.CatapultShot, stone.Position, -4f);
                break;

            case ProjectileFired shot:
                PlayAt(Sound.ArrowShot, shot.Position, -12f);
                break;

            case UnitHealed healed when healed.Amount > 0:
                PlayAt(Sound.UnitReady, healed.Position, -18f); // a soft chime
                break;

            case UnitDied died:
                PlayAt(Sound.UnitDeath, died.Position, -6f);
                break;

            case BuildingDestroyed destroyed:
                PlayAt(Sound.BuildingDestroyed, destroyed.Position, 2f, margin: 600f);
                break;

            case BuildingDemolished demolished:
                PlayAt(Sound.BuildingDestroyed, demolished.Position, -2f, margin: 600f);
                break;

            case BuildPlanned planned when planned.FactionId == player:
                PlayUi(Sound.BuildingPlaced, -10f);
                break;

            case BuildingPlaced placed when placed.FactionId == player:
                PlayUi(Sound.BuildingPlaced, -6f);
                break;

            case BuildingCompleted completed when completed.FactionId == player:
                PlayUi(Sound.BuildingCompleted, -4f);
                break;

            case FortCaptured taken when taken.FactionId == player:
                PlayUi(Sound.BuildingCompleted, -2f);
                break;

            case FortCaptured lost when lost.FromFactionId == player:
                PlayAt(Sound.BuildingDestroyed, lost.Position, -2f, margin: 600f);
                break;

            case OrderRejected order when order.FactionId == player:
            case AidRejected aid when aid.FactionId == player:
            case RecruitRejected rejected when rejected.FactionId == player:
            case BuildRejected built when built.FactionId == player:
            case UpgradeRejected upgrade when upgrade.FactionId == player:
                PlayUi(Sound.Deny, -10f);
                break;

            case GoldLooted loot when loot.FactionId == player:
                PlayAt(Sound.Coin, loot.Position, -4f, margin: 600f);
                break;

            case UnitPromoted promoted when promoted.FactionId == player:
                PlayAt(Sound.Promotion, promoted.Position, -6f, margin: 600f);
                break;

            case UnitRecruited recruited when recruited.FactionId == player:
                PlayUi(Sound.UnitReady, -10f);
                break;

            case PeaceOffered offer when offer.OtherFactionId == player:
                PlayUi(Sound.BuildingCompleted, -4f); // a herald's call: someone wants peace
                break;

            case PeaceMade made when made.FactionId == player || made.OtherFactionId == player:
                PlayUi(Sound.UnitReady, -4f);
                break;

            case WarDeclared war when war.OtherFactionId == player:
            case WarBegan began when began.FactionId == player || began.OtherFactionId == player:
                PlayAlert();
                break;

            case FactionEliminated eliminated when eliminated.FactionId == player:
                PlayUi(Sound.Defeat, 0f);
                break;

            case MatchEnded ended:
                PlayUi(ended.WinningTeam == _match.LocalTeam ? Sound.Victory : Sound.Defeat, 0f);
                break;

            case WaveIncoming:
                PlayUi(Sound.Horn, -6f);
                break;

            case WaveStarted:
                PlayUi(Sound.Horn, 0f);
                break;

            case WaveCleared:
                PlayUi(Sound.BuildingCompleted, -2f);
                break;
        }
    }

    public void PlayAlert() => PlayUi(Sound.Alert, -6f);

    /// <summary>The player gave an order: a soft tick.</summary>
    public void PlayOrder() => PlayUi(Sound.Order, -16f);

    /// <summary>Stops playback and releases the recordings when the match goes away.</summary>
    public override void _ExitTree() => StopAll();

    public void StopAll()
    {
        foreach (var voice in _world)
        {
            voice.Stop();
            voice.Stream = null;
        }

        foreach (var voice in _ui)
        {
            voice.Stop();
            voice.Stream = null;
        }

        _bank?.Dispose();
        _bank = null;
    }

    public void Gallop(SimVector2 position, int horses) =>
        PlayAt(Sound.Hooves, position, Mathf.Min(-9f, -16f + horses), pitch: 0.97f + 0.04f * Mathf.Sin(_match.Sim.Tick));

    private void PlayAt(Sound sound, SimVector2 simPosition, float volumeDb, float margin = AudibleMargin, float pitch = 1f)
    {
        var position = SimConvert.ToWorld(simPosition);
        if (_bank == null || !IsNearScreen(position, margin) || !Throttle(sound))
            return;

        var voice = _world[_nextVoice];
        _nextVoice = (_nextVoice + 1) % _world.Count;
        voice.Stream = _bank.Next(sound);
        voice.GlobalPosition = position;
        voice.PitchScale = pitch;
        voice.VolumeDb = volumeDb;
        voice.Play();
    }

    private void PlayUi(Sound sound, float volumeDb)
    {
        if (_bank == null || !Throttle(sound))
            return;

        var voice = _ui[_nextUi];
        _nextUi = (_nextUi + 1) % _ui.Count;
        voice.Stream = _bank.Next(sound);
        voice.VolumeDb = volumeDb;
        voice.Play();
    }

    private bool Throttle(Sound sound)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        if (_lastPlayed.TryGetValue(sound, out double last) && now - last < MinInterval.GetValueOrDefault(sound, 0.0))
            return false;

        _lastPlayed[sound] = now;

        return true;
    }

    private bool IsNearScreen(Vector2 world, float margin)
    {
        var view = _match.Camera.VisibleRect.Grow(margin);
        return world.X >= view.Position.X && world.X <= view.End.X && world.Y >= view.Position.Y && world.Y <= view.End.Y;
    }
}
