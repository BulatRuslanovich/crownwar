using System;
using Godot;
using Warcrown.Core;

namespace Warcrown.UI;

/// <summary>Edits <see cref="GameSettings"/>; changes apply immediately and are saved on Back.</summary>
public partial class SettingsPanel : Control
{
    private HSlider _volume = null!;
    private HSlider _music = null!;
    private HSlider _sounds = null!;
    private CheckBox _fullscreen = null!;
    private OptionButton _uiScale = null!;
    private CheckBox _edgePan = null!;
    private HSlider _shake = null!;
    private OptionButton _language = null!;
    private bool _loading;

    /// <summary>Raised when the player closes the panel.</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        var rows = GetNode<Control>("Center/Panel/Rows");
        var grid = rows.GetNode<Control>("Grid");
        _volume = grid.GetNode<HSlider>("Volume");
        _music = grid.GetNode<HSlider>("Music");
        _sounds = grid.GetNode<HSlider>("Sounds");
        _fullscreen = grid.GetNode<CheckBox>("Fullscreen");
        _uiScale = grid.GetNode<OptionButton>("UiScale");
        _edgePan = grid.GetNode<CheckBox>("EdgePan");
        _shake = grid.GetNode<HSlider>("Shake");
        _language = grid.GetNode<OptionButton>("Language");

        foreach (float scale in GameSettings.UiScales)
            _uiScale.AddItem($"{scale * 100:0}%");

        _language.AddItem("SETTINGS_LANGUAGE_SYSTEM");
        _language.AddItem("English");
        _language.AddItem("Русский");

        _volume.ValueChanged += _ => Changed();
        _music.ValueChanged += _ => Changed();
        _sounds.ValueChanged += _ => Changed();

        if (GameSettings.Instance is { } settings)
        {
            _fullscreen.Toggled += settings.SetFullscreen;
            settings.FullscreenChanged += _fullscreen.SetPressedNoSignal;
        }

        _uiScale.ItemSelected += _ => Changed();
        _edgePan.Toggled += _ => Changed();
        _shake.ValueChanged += _ => Changed();
        _language.ItemSelected += _ => Changed();
        rows.GetNode<Button>("Back").Pressed += Close;
        VisibilityChanged += () =>
        {
            if (IsVisibleInTree())
            {
                LoadValues();
                _volume.GrabFocus();
            }
        };
        LoadValues();
    }

    public override void _ExitTree()
    {
        if (GameSettings.Instance is { } settings)
            settings.FullscreenChanged -= _fullscreen.SetPressedNoSignal;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (IsVisibleInTree() && @event is InputEventKey { PhysicalKeycode: Key.Escape, Pressed: true, Echo: false })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void LoadValues()
    {
        if (GameSettings.Instance is not { } s)
            return;

        _loading = true;
        _volume.Value = s.MasterVolume;
        _music.Value = s.MusicVolume;
        _sounds.Value = s.SoundVolume;
        _fullscreen.SetPressedNoSignal(s.Fullscreen);
        _uiScale.Selected = Math.Max(0, Array.IndexOf(GameSettings.UiScales, s.UiScale));
        _edgePan.ButtonPressed = s.EdgePan;
        _shake.Value = s.ScreenShake;
        _language.Selected = Math.Max(0, Array.IndexOf(GameSettings.Languages, s.Language));
        _loading = false;
    }

    private void Changed()
    {
        if (_loading || GameSettings.Instance is not { } s)
            return;

        s.MasterVolume = (float)_volume.Value;
        s.MusicVolume = (float)_music.Value;
        s.SoundVolume = (float)_sounds.Value;
        s.UiScale = GameSettings.UiScales[Math.Max(0, _uiScale.Selected)];
        s.EdgePan = _edgePan.ButtonPressed;
        s.ScreenShake = (float)_shake.Value;
        s.Language = GameSettings.Languages[Math.Max(0, _language.Selected)];
        s.Apply();
    }

    private void Close()
    {
        GameSettings.Instance?.Save();
        Visible = false;
        Closed?.Invoke();
    }
}
