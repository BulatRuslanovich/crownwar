using System;
using Godot;

namespace Warcrown.UI;

/// <summary>A field guide shared by the main menu and the pause screen.</summary>
public partial class HowToPlay : Control
{
    private static readonly (string Title, string Body)[] Chapters =
    {
        ("HELP_START", "HELP_START_TEXT"),
        ("HELP_ECONOMY", "HELP_ECONOMY_TEXT"),
        ("HELP_ARMY", "HELP_ARMY_TEXT"),
        ("HELP_CONTROLS", "HELP_CONTROLS_TEXT"),
        ("MENU_NETWORK", "HELP_NETWORK_TEXT"),
        ("MODE_DEFENSE", "HELP_DEFENSE_TEXT"),
        ("HELP_ABOUT", "HELP_ABOUT_TEXT"),
    };

    private readonly ButtonGroup _tabs = new();
    private RichTextLabel _text = null!;
    private string _page = Chapters[0].Body;

    public event Action? Closed;

    public override void _Ready()
    {
        var rows = GetNode<Control>("Center/Panel/Rows");
        var chapters = rows.GetNode<HBoxContainer>("Chapters");
        _text = rows.GetNode<RichTextLabel>("Text");

        foreach (var (title, body) in Chapters)
        {
            var button = new Button
            {
                Text = title,
                ToggleMode = true,
                ButtonGroup = _tabs,
                ButtonPressed = body == _page,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };

            button.Pressed += () => ShowPage(body);
            chapters.AddChild(button);
        }

        rows.GetNode<Button>("Back").Pressed += Close;
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree())
                return;

            ShowPage(_page);
            _tabs.GetPressedButton()?.GrabFocus();
        };
    }

    private void ShowPage(string body)
    {
        _page = body;

        if (body == "HELP_ABOUT_TEXT")
        {
            _text.Text = string.Format(Tr(body), Net.GameVersion.Number);
            _text.AddText("\n\n" + Engine.GetLicenseText());
            _text.AddText("\n\n" + FileAccess.GetFileAsString("res://Assets/Fonts/PressStart2P-OFL.txt"));
        }
        else
        {
            _text.Text = Tr(body);
        }

        _text.ScrollToLine(0);
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (!IsVisibleInTree() || @event is not InputEventKey { PhysicalKeycode: Key.Escape, Pressed: true, Echo: false })
            return;

        GetViewport().SetInputAsHandled();
        Close();
    }

    private void Close()
    {
        Visible = false;
        Closed?.Invoke();
    }
}
