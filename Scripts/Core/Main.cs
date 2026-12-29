using Godot;
using Warcrown.Net;
using Warcrown.UI;

namespace Warcrown.Core;

/// <summary>
/// Application root and screen switcher: main menu ↔ match, and for network games
/// network menu → lobby → match. Restarting or leaving a match frees the whole match scene and builds
/// a fresh one, so no state leaks between matches. A network game lives in one <see cref="NetSession"/>
/// from the network menu until the player goes back to the main menu.
/// </summary>
public partial class Main : Node
{
    [Export] public PackedScene MenuScene { get; set; } = null!;
    [Export] public PackedScene MatchScene { get; set; } = null!;
    [Export] public PackedScene NetMenuScene { get; set; } = null!;
    [Export] public PackedScene LobbyScene { get; set; } = null!;

    private Node? _screen;

    /// <summary>Menus are drawn on their own layer, above the backdrop match and its camera.</summary>
    private CanvasLayer _ui = null!;

    /// <summary>A bot match playing behind the menus.</summary>
    private MatchController? _backdrop;
    private SinglePlayerSetup _lastSetup = new();
    private NetSession? _session;
    private Audio.MusicPlayer _music = null!;
    private Audio.UiSounds? _uiSounds;
    private bool _quitting;
    private TileSet? _terrainTiles;
    private int? _foregroundFps;

    // Both the backdrop and matches use the same immutable terrain atlas.
    internal TileSet TerrainTiles => _terrainTiles ??= World.MapView.CreateTileSet();

    public override void _EnterTree()
    {
        InputActions.Register();

        // Hooked before any screen exists, so every button gets its click.
        _uiSounds = new Audio.UiSounds { Name = "UiSounds" };
        AddChild(_uiSounds);
        UI.Cursors.Install();
    }

    // Movie capture and --quit-after can close the tree without passing through QuitGame.
    public override void _ExitTree()
    {
        _terrainTiles?.Dispose();
        UI.Cursors.Uninstall();
    }

    public override void _Ready()
    {
        _ui = new CanvasLayer { Name = "Ui", Layer = 10 };
        AddChild(_ui);

#if DEBUG
        var args = OS.GetCmdlineUserArgs();
        if (RunDevExport(args))
            return;
#endif

        _music = new Audio.MusicPlayer { Name = "Music" };
        AddChild(_music);
        GetTree().AutoAcceptQuit = false; // closing the window goes through QuitGame too

#if DEBUG
        if (!StartFromDevOptions(args))
            ShowMenu();

        ScheduleDevRuns(args);
#else
        ShowMenu();
#endif
    }

    public override void _Process(double delta)
    {
        if (_music == null || _quitting)
            return;

        var match = _screen as MatchController;
        _music.Track = match switch
        {
            null => Audio.MusicTrack.Menu,
            { Sim.IsNight: true } => Audio.MusicTrack.Night,
            _ => Audio.MusicTrack.Day,
        };
        _music.Intensity = match?.MusicLevel ?? 0;
    }

    public void ShowMenu()
    {
        EndSession();
        GetTree().Paused = false;
        EnsureBackdrop();

        var menu = MenuScene.Instantiate<MainMenu>();
        menu.Setup = _lastSetup;
        menu.StartRequested += setup =>
        {
            _lastSetup = setup;
            StartMatch(setup.CreateMatch());
        };
        menu.NetworkRequested += () => ShowNetMenu(null);
        menu.QuitRequested += QuitGame;
        Replace(menu);
    }

    private MatchController StartMatch(MatchConfig config)
    {
        var match = CreateMatch(config, null);

        // Retry the same battlefield. A blank seed in the menu still rolls a new one next time.
        match.RestartRequested += () => StartMatch(config with { Seed = match.ActualSeed });
        match.MenuRequested += ShowMenu;

        return match;
    }

    private MatchController CreateMatch(MatchConfig config, NetMatchDriver? net)
    {
        GetTree().Paused = false;
        FreeBackdrop();

        var match = MatchScene.Instantiate<MatchController>();
        match.Config = config;
        match.Net = net;
        Replace(match);

        return match;
    }

    /// <summary>Black over everything, faded out whenever a new screen comes up (see <see cref="Replace"/>).</summary>
    private ColorRect? _curtain;

    private void Replace(Node screen)
    {
        FadeFromBlack();

        if (_screen != null)
        {
            _screen.GetParent().RemoveChild(_screen);
            _screen.QueueFree();
        }

        _screen = screen;

        if (screen is Control)
            _ui.AddChild(screen);
        else
            AddChild(screen);
    }

    /// <summary>A new screen does not cut in: it comes out of the dark in a moment (not the very first one, after the splash).</summary>
    private void FadeFromBlack()
    {
        if (_screen == null)
            return;

        if (_curtain == null)
        {
            var layer = new CanvasLayer { Name = "Curtain", Layer = 100, ProcessMode = ProcessModeEnum.Always };
            AddChild(layer);
            _curtain = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
            _curtain.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            layer.AddChild(_curtain);
        }

        _curtain.Modulate = Colors.White;
        _curtain.CreateTween().TweenProperty(_curtain, "modulate:a", 0f, 0.35).SetEase(Tween.EaseType.Out);
    }

    /// <summary>Starts the living backdrop behind the menus, unless one is already playing.</summary>
    private void EnsureBackdrop()
    {
        if (_backdrop != null)
            return;

        _backdrop = MatchScene.Instantiate<MatchController>();
        _backdrop.Name = "Backdrop";
        _backdrop.Config = MatchConfig.ShowcaseMatch((int)(GD.Randi() & int.MaxValue));
        _backdrop.ShowcaseFinished += () => Callable.From(() =>
        {
            FreeBackdrop();
            if (_screen is not MatchController)
                EnsureBackdrop();
        }).CallDeferred();
        AddChild(_backdrop);
        MoveChild(_backdrop, 0); // behind everything else

        if (_foregroundFps != null)
            _backdrop.ProcessMode = ProcessModeEnum.Disabled;
    }

    private void FreeBackdrop()
    {
        if (_backdrop == null)
            return;

        RemoveChild(_backdrop);
        _backdrop.QueueFree();
        _backdrop = null;
    }

    public override void _Notification(int what)
    {
        switch ((long)what)
        {
            case NotificationWMCloseRequest:
                QuitGame();
                break;

            case NotificationApplicationFocusOut:
                // Pause only the decorative battle. Real matches still need all 20 network ticks.
                _foregroundFps ??= Engine.MaxFps;
                if (Engine.MaxFps is 0 or > 30)
                    Engine.MaxFps = 30;

                if (_backdrop != null)
                    _backdrop.ProcessMode = ProcessModeEnum.Disabled;

                break;

            case NotificationApplicationFocusIn when _foregroundFps is int previous:
                Engine.MaxFps = previous;
                _foregroundFps = null;

                if (_backdrop != null)
                    _backdrop.ProcessMode = ProcessModeEnum.Inherit;

                break;
        }
    }

    /// <summary>
    /// Quits once the music has stopped. The audio thread lets go of a stopped stream a moment later;
    /// quitting in the same frame would leave it referenced at exit (reported as leaked instances).
    /// </summary>
    public async void QuitGame()
    {
        if (_quitting)
            return;

        _quitting = true;
        _music?.StopAll();
        _uiSounds?.StopAll();

        if (_screen is MatchController match)
            match.StopSounds();

        await ToSignal(GetTree().CreateTimer(0.15, processAlways: true), SceneTreeTimer.SignalName.Timeout);
        GetTree().Quit();
    }
}
