using System.Globalization;
using Godot;
using Warcrown.Core;
using Warcrown.Interaction;

namespace Warcrown.UI;

/// <summary>The pause menu stays interactive while single-player simulation is frozen.</summary>
public partial class PauseMenu : CanvasLayer
{
    private MatchController _match = null!;
    private BuildPlacement _placement = null!;
    private Control _menu = null!;
    private SettingsPanel _settings = null!;
    private HowToPlay _help = null!;
    private Button _resume = null!;
    private Button _seed = null!;
    private Label _pausedBy = null!;
    private string? _player;
    private Tween? _copyFeedback;

    public void Initialize(MatchController match, BuildPlacement placement)
    {
        _match = match;
        _placement = placement;
        _menu = GetNode<Control>("Dim/Center");
        _settings = GetNode<SettingsPanel>("Settings");
        _settings.Visible = false;
        _help = GetNode<HowToPlay>("HowToPlay");

        var rows = _menu.GetNode<Control>("Panel/Rows");
        _pausedBy = rows.GetNode<Label>("PausedBy");
        _seed = rows.GetNode<Button>("Seed");
        _seed.Icon = Icons.Glyph(Icons.Symbol.Copy);
        _seed.Pressed += CopySeed;

        if (_match.Net?.Session.Room is { } room)
            RoomInvitation.AddTo(rows, _seed.GetIndex() + 1, room);

        _resume = rows.GetNode<Button>("Resume");
        _resume.Pressed += () => _match.SetPaused(false);

        var restart = rows.GetNode<Button>("Restart");
        restart.Visible = _match.Net == null;
        restart.Pressed += _match.RequestRestart;

        var help = rows.GetNode<Button>("Help");
        help.Pressed += () => OpenPanel(_help);
        _help.Closed += () => ReturnToMenu(help);

        var settings = rows.GetNode<Button>("Settings");
        settings.Pressed += () => OpenPanel(_settings);
        _settings.Closed += () => ReturnToMenu(settings);

        rows.GetNode<Button>("Menu").Pressed += _match.RequestMenu;
        Visible = false;
        VisibilityChanged += OnVisibilityChanged;
    }

    private void OnVisibilityChanged()
    {
        if (!Visible)
        {
            // A peer may resume while we are still reading the guide or changing settings.
            if (_settings.Visible)
                GameSettings.Instance?.Save();

            _settings.Visible = false;
            _help.Visible = false;
            _menu.Visible = true;

            return;
        }

        UiMotion.FadeIn(GetNode<CanvasItem>("Dim"), 0.15);
        ReturnToMenu(_resume);
    }

    private void OpenPanel(Control panel)
    {
        _menu.Visible = false;
        panel.Visible = true;
    }

    private void ReturnToMenu(Button button)
    {
        _copyFeedback?.Kill();
        ShowSeed();
        ShowPausedBy(_player);
        _menu.Visible = true;
        button.GrabFocus();
    }

    private void ShowSeed() => _seed.Text = string.Format(Tr("PAUSE_SEED"), _match.ActualSeed);

    private void CopySeed()
    {
        DisplayServer.ClipboardSet(_match.ActualSeed.ToString(CultureInfo.InvariantCulture));
        _seed.Text = string.Format(Tr("PAUSE_COPIED"), _match.ActualSeed);

        _copyFeedback?.Kill();
        _copyFeedback = _seed.CreateTween();
        _copyFeedback.TweenInterval(1.5);
        _copyFeedback.TweenCallback(Callable.From(ShowSeed));
    }

    public void ShowPausedBy(string? name)
    {
        _player = name;
        _pausedBy.Visible = name != null;
        if (name != null)
            _pausedBy.Text = string.Format(Tr("NET_PAUSED_BY"), name);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { PhysicalKeycode: Key.Escape, Pressed: true, Echo: false })
            return;

        if (_settings.Visible || _help.Visible)
            return; // the open panel handles Escape

        if (!_match.IsPaused && _placement.IsActive)
            return; // cancel placement first

        _match.SetPaused(!_match.IsPaused);
        GetViewport().SetInputAsHandled();
    }
}
