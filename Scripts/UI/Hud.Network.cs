using System.Linq;
using Godot;
using Warcrown.Sim.Net;

namespace Warcrown.UI;

public partial class Hud
{
    private LineEdit? _chatInput;
    private Label _channel = null!, _networkWait = null!;
    private RichTextLabel _chatHistory = null!;
    private double _showChat;
    private bool _teamChat;

    private void CreateNetworkHud()
    {
        if (_match.Net is not { } net)
            return;

        _networkWait = new Label
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = UiPalette.Highlight,
        };
        AddChild(_networkWait);
        _networkWait.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _networkWait.GrowHorizontal = Control.GrowDirection.Both;
        _networkWait.Position += Vector2.Down * 62;
        _networkWait.AddThemeConstantOverride("outline_size", 5);
        UiMotion.FitOverlay(_networkWait);

        var box = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(415, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Theme = GD.Load<Theme>("res://Assets/UI/menu_theme.tres")
        };
        AddChild(box);
        box.AnchorTop = box.AnchorBottom = 0.25f;
        box.OffsetLeft = 12;
        box.OffsetTop = 0;
        UiMotion.FitOverlay(box, 0, widthFraction: 0.4f);
        _chatHistory = new RichTextLabel
        {
            ScrollFollowing = true,
            CustomMinimumSize = new Vector2(0, 116),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _chatHistory.AddThemeFontSizeOverride("normal_font_size", 15);
        _chatHistory.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = new Color("0a101dca"),
            ContentMarginLeft = 9,
            ContentMarginRight = 9,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
        });
        box.AddChild(_chatHistory);

        var row = new HBoxContainer { Visible = false };
        _channel = new Label { VerticalAlignment = VerticalAlignment.Center };
        _channel.AddThemeConstantOverride("outline_size", 5);
        _channel.AddThemeColorOverride("font_outline_color", UiPalette.Outline);
        _chatInput = new LineEdit { MaxLength = 120, PlaceholderText = "CHAT_HINT", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _chatInput.TextSubmitted += text =>
        {
            net.Session.Say(text, _teamChat);
            CloseChat();
        };
        _chatInput.FocusExited += CloseChat;
        row.AddChild(_channel);
        row.AddChild(_chatInput);
        box.AddChild(row);
        net.Session.ChatReceived += ReceiveChat;

        var open = new Button { Text = "CHAT_BUTTON", TooltipText = Tr("CHAT_HELP"), FocusMode = Control.FocusModeEnum.None };
        open.AddThemeFontSizeOverride("font_size", 14);
        open.Pressed += () => OpenChat(false);
        GetNode("ResourceBar/Row").AddChild(open);
    }

    private void ReceiveChat(string sender, string text, bool team)
    {
        if (_chatHistory.GetParagraphCount() >= 48)
            _chatHistory.RemoveParagraph(0);
        if (_chatHistory.GetTotalCharacterCount() > 0)
            _chatHistory.Newline();

        _chatHistory.PushColor(team ? UiPalette.Friendly : UiPalette.Highlight);
        _chatHistory.AddText((team ? "[" + Tr("CHAT_TEAM") + "] " : "") + sender + "   ");
        _chatHistory.Pop();
        _chatHistory.AddText(text);
        _showChat = 8;
    }

    private void OpenChat(bool team)
    {
        if (_chatInput == null || _match.IsPaused || _match.Sim.IsOver)
            return;

        _teamChat = team;
        _channel.Text = Tr(team ? "CHAT_TEAM" : "CHAT_ALL");
        _chatInput.GetParent<Control>().Show();
        _chatInput.GrabFocus();
        _chatHistory.Visible = true;
        _chatHistory.MouseFilter = Control.MouseFilterEnum.Stop;
    }

    private void CloseChat()
    {
        if (_chatInput == null)
            return;

        _chatInput.Clear();
        _chatInput.GetParent<Control>().Hide();
        _chatHistory.MouseFilter = Control.MouseFilterEnum.Ignore;
    }

    public override void _Input(InputEvent input)
    {
        if (_chatInput == null || input is not InputEventKey { Pressed: true, Echo: false } key)
            return;

        if (_chatInput.HasFocus())
        {
            if (key.Keycode != Key.Escape)
                return;

            CloseChat();
            GetViewport().SetInputAsHandled();
        }
        else if (key.Keycode is Key.Enter or Key.KpEnter && !_match.IsPaused && !_match.Sim.IsOver
                 && GetViewport().GuiGetFocusOwner() is not LineEdit)
        {
            OpenChat(key.ShiftPressed);
            GetViewport().SetInputAsHandled();
        }
    }

    private void UpdateNetworkHud(double delta)
    {
        if (_match.Net is not { } net)
            return;

        _showChat -= delta;
        _chatHistory.Visible = _chatInput!.HasFocus() || _showChat > 0 && !_scoreboard.Visible && !Diplomacy.Visible;
        _networkWait.Visible = _match.CatchingUp || _match.WaitingForPlayers;
        _messages.Visible = !_networkWait.Visible;

        if (!_networkWait.Visible)
            return;

        if (_match.CatchingUp)
        {
            _networkWait.Text = string.Format(Tr("NET_REJOINING"), _match.CatchUpProgress * 100f);
            return;
        }

        var session = net.Session;
        LinkMessage? worst = Enumerable.Range(0, _match.Config.Slots.Count).Select(session.LinkStatus)
            .OfType<LinkMessage>().Where(s => !s.Returning && s.Ping >= 0).MaxBy(s => s.Silence);
        if (!net.IsHost && session.HostSilence > 1000)
            worst = new LinkMessage(0, (int)System.Math.Max(0, net.PingMilliseconds), 0, 0, session.HostSilence, false);

        _networkWait.Text = worst is { Silence: >= 200 } ? string.Format(Tr("LINK_WAIT"),
            Names.Player(_match, worst.Faction), worst.Ping, worst.Silence / 1000f) : Tr("NET_WAITING");
    }
}
