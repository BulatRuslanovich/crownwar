using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Warcrown.Core;
using Warcrown.Net;
using Warcrown.Sim.AI;
using Warcrown.Sim.Core;
using Warcrown.Sim.Net;

namespace Warcrown.UI;

public partial class Lobby : Control
{
    private sealed record Seat(Label Name, OptionButton Kind, OptionButton Team, OptionButton Color,
        OptionButton Position, Label State, Label Ping);

    private readonly List<Seat> _seats = new();
    private readonly LobbyMap _map = new() { CustomMinimumSize = new Vector2(260, 260), SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly OptionButton _mode = new(), _preset = new();
    private readonly CheckButton _hidden = new() { Text = "LOBBY_HIDE" };
    private readonly Button _vote = new(), _ready = new();
    private readonly LineEdit _seed = new() { MaxLength = 32, CustomMinimumSize = new Vector2(140, 0), SelectAllOnFocus = true };
    private readonly Label _rules = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = UiPalette.TextMuted };
    private readonly HBoxContainer _sandbox = new();
    private readonly SpinBox _gold = new() { MaxValue = 5000, Step = 50 };
    private readonly SpinBox _cap = new() { MaxValue = 100, Step = 5 };
    private readonly CheckButton _free = new() { Text = "LOBBY_FREE" };
    private readonly RichTextLabel _log = new() { CustomMinimumSize = new Vector2(0, 84), ScrollFollowing = true };
    private readonly LineEdit _line = new() { PlaceholderText = "CHAT_HINT", MaxLength = 120, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private Button _start = null!;
    private Label _hint = null!;
    private NetSession _session = null!;
    private bool _refreshing;
    private double _untilPing;
    private int? _shownSeed;
    private static readonly string[] Presets = { "CLASSIC", "BLITZ", "GRAND", "DARK", "ROYALE", "SIEGE", "SANDBOX" };
    private static readonly string[] ColorsByName = { "BLUE", "RED", "GOLD_COLOR", "VIOLET", "GREEN", "ORANGE" };
    public event Action? LeaveRequested;

    public void Initialize(NetSession session) => _session = session;

    private int Own => _session.Slots.FindIndex(s => s.Kind == NetSlotKind.Human && s.PeerId == _session.LocalPeerId);

    public static string ModeKey(MatchMode mode) => mode == MatchMode.Defense ? "MODE_DEFENSE" : "MODE_VERSUS";

    public override void _Ready()
    {
        var rows = GetNode<VBoxContainer>("Center/Panel/Rows");
        rows.CustomMinimumSize = new Vector2(1010, 0);
        rows.AddThemeConstantOverride("separation", 8);
        ConfigureHeader(rows);

        var body = new HBoxContainer();
        rows.AddChild(body);
        rows.MoveChild(body, _hint.GetIndex());
        body.AddThemeConstantOverride("separation", 16);

        var left = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        left.AddThemeConstantOverride("separation", 8);
        body.AddChild(left);

        AddRules(left);
        AddSandbox(left);
        AddSeats(left);
        AddChat(left);
        AddMap(body);

        _session.ChatReceived += OnChat;
        _session.LobbyUpdated += Refresh;
        Refresh();
        _ready.GrabFocus();
    }

    private void ConfigureHeader(VBoxContainer rows)
    {
        var info = rows.GetNode<Label>("Info");
        info.Visible = _session.IsHost && _session.Room == null;
        if (_session.Room is { } room)
            RoomInvitation.AddTo(rows, info.GetIndex(), room);
        else if (_session.IsHost)
        {
            info.Text = string.Format(Tr("NET_HOST_ADDRESS"), string.Join(", ", LocalAddresses()));
            if (!_session.CanAnswerSearch)
                info.Text += " " + Tr("NET_NO_PROBES");

            info.AddThemeFontSizeOverride("font_size", 14);
        }

        _hint = rows.GetNode<Label>("Hint");

        var buttons = rows.GetNode<HBoxContainer>("Buttons");
        _start = buttons.GetNode<Button>("Start");
        _start.Visible = _session.IsHost;
        _start.Pressed += _session.BeginCountdown;
        buttons.GetNode<Button>("Leave").Pressed += () => LeaveRequested?.Invoke();
        buttons.AddChild(_ready);
        buttons.MoveChild(_ready, 0);
        _ready.Pressed += () => ToggleChoice(LobbyChoice.Ready);
    }

    private void AddRules(VBoxContainer left)
    {
        var settings = new HBoxContainer();
        left.AddChild(settings);

        foreach (var m in Enum.GetValues<MatchMode>())
            _mode.AddItem(ModeKey(m));
        foreach (var key in Presets)
            _preset.AddItem("PRESET_" + key);

        _mode.ItemSelected += i => _session.SetMode((MatchMode)i);
        _preset.ItemSelected += i => _session.SetOptions(new MatchOptions((MatchPreset)i, _hidden.ButtonPressed, 500));
        _hidden.Toggled += value =>
        {
            if (!_refreshing)
                _session.SetOptions(_session.Options with { HideStarts = value });
        };
        _mode.Disabled = _preset.Disabled = _hidden.Disabled = !_session.IsHost;
        settings.AddChild(_mode);
        settings.AddChild(_preset);
        settings.AddChild(_hidden);
        left.AddChild(_rules);
        _rules.AddThemeFontSizeOverride("font_size", 15);
    }

    private void AddSandbox(VBoxContainer left)
    {
        left.AddChild(_sandbox);
        _sandbox.AddChild(new Label { Text = "LOBBY_GOLD" });
        _sandbox.AddChild(_gold);
        _sandbox.AddChild(new Label { Text = "LOBBY_CAP" });
        _sandbox.AddChild(_cap);
        _sandbox.AddChild(_free);
        _gold.Editable = _cap.Editable = _session.IsHost;
        _free.Disabled = !_session.IsHost;
        _gold.ValueChanged += _ => SandboxChanged();
        _cap.ValueChanged += _ => SandboxChanged();
        _free.Toggled += _ => SandboxChanged();
    }

    private void AddSeats(VBoxContainer left)
    {
        var grid = new GridContainer { Columns = 7 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 5);
        left.AddChild(grid);

        foreach (var name in new[] { "SCORE_PLAYER", "LOBBY_SEAT", "SCORE_TEAM", "LOBBY_COLOR", "LOBBY_POS", "SCORE_STATUS", "LOBBY_LINK" })
            grid.AddChild(new Label { Text = name, ThemeTypeVariation = "HeaderSmall" });
        for (int i = 0; i < NetSession.MaxSlots; i++)
            _seats.Add(CreateSeat(grid, i));
    }

    private void AddChat(VBoxContainer left)
    {
        left.AddChild(new HSeparator());
        left.AddChild(_log);
        _log.AddThemeFontSizeOverride("normal_font_size", 15);
        _log.PushColor(UiPalette.TextMuted);
        _log.AddText(Tr("LOBBY_CHAT"));
        _log.Pop();

        var chat = new HBoxContainer();
        left.AddChild(chat);
        chat.AddChild(_line);

        var send = new Button { Text = "CHAT_SEND" };
        chat.AddChild(send);
        send.Pressed += SubmitChat;
        _line.TextSubmitted += _ => SubmitChat();
    }

    private void AddMap(HBoxContainer body)
    {
        var right = new VBoxContainer();
        body.AddChild(right);
        right.AddChild(_map);

        var seedRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        right.AddChild(seedRow);
        seedRow.AddChild(new Label { Text = "MENU_SEED" });
        seedRow.AddChild(_seed);
        _seed.Editable = _session.IsHost;
        _seed.TextChanged += value =>
        {
            bool valid = int.TryParse(value, out int parsed) && parsed >= 0;
            _seed.Modulate = valid ? Colors.White : UiPalette.Problem;
            _seed.TooltipText = valid ? "" : "MENU_SEED_ERROR";
        };
        _seed.TextSubmitted += _ => SetSeed();
        _seed.FocusExited += SetSeed;
        right.AddChild(_vote);
        _vote.Pressed += () => ToggleChoice(LobbyChoice.Reroll);
        _vote.TooltipText = Tr("LOBBY_VOTE_HINT");
    }

    private void ToggleChoice(LobbyChoice choice)
    {
        int own = Own;
        if (own < 0 || _session.InMatch)
            return;

        var slot = _session.Slots[own];
        bool active = choice == LobbyChoice.Ready ? slot.Ready : slot.Reroll;
        _session.Choose(choice, active ? 0 : 1);
    }

    private void SetSeed()
    {
        if (!_session.IsHost || _session.InMatch)
            return;

        if (int.TryParse(_seed.Text, out int seed) && seed >= 0)
            _session.SetSeed(seed);
        else
            UiMotion.Pulse(_seed, 1.05f);

        ShowMapSeed();
    }

    private void ShowMapSeed()
    {
        _seed.Text = _session.MapSeed.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _seed.Modulate = Colors.White;
        _seed.TooltipText = "";
    }

    private void SandboxChanged()
    {
        if (_refreshing)
            return;

        _session.SetOptions(_session.Options with
        {
            SandboxGold = (int)_gold.Value,
            ExtraCap = (byte)_cap.Value,
            FreeUpkeep = _free.ButtonPressed,
        });
    }

    private void SubmitChat()
    {
        _session.Say(_line.Text, false);
        _line.Clear();
        _line.GrabFocus();
    }

    private void OnChat(string name, string text, bool _)
    {
        if (_log.GetParagraphCount() > 64)
            _log.RemoveParagraph(0);

        _log.Newline();
        _log.PushColor(UiPalette.Highlight);
        _log.AddText(name + "   ");
        _log.Pop();
        _log.AddText(text);
    }

    public override void _ExitTree()
    {
        _session.LobbyUpdated -= Refresh;
        _session.ChatReceived -= OnChat;
    }

    public override void _Process(double delta)
    {
        if ((_untilPing -= delta) > 0)
            return;

        _untilPing = 0.5;

        for (int i = 0; i < _session.Slots.Count; i++)
        {
            var slot = _session.Slots[i];
            var link = _session.LinkStatus(i);
            _seats[i].Ping.Text = slot.Kind != NetSlotKind.Human ? "" : slot.PeerId == 1
                ? Tr("NET_HOST_COLUMN") : link is { Ping: >= 0 } ? string.Format(Tr("NET_PING"), link.Ping) : "…";
        }
    }

    private Seat CreateSeat(GridContainer grid, int i)
    {
        var name = new Label { CustomMinimumSize = new Vector2(128, 0), ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var kind = new OptionButton();
        kind.AddItem("NET_SLOT_OPEN");

        foreach (var difficulty in Difficulties.All)
            kind.AddItem(Difficulties.SlotKey(difficulty));

        kind.AddItem("NET_SLOT_PLAYER");
        kind.SetItemDisabled(kind.ItemCount - 1, true);
        kind.ItemSelected += n => _session.SetSlot(i, n == 0 ? NetSlotKind.Empty : NetSlotKind.Bot,
            n == 0 ? BotDifficulty.Normal : Difficulties.All[n - 1]);

        var team = new OptionButton();
        var position = new OptionButton();

        for (int index = 1; index <= NetSession.MaxSlots; index++)
        {
            team.AddItem(index.ToString());
            position.AddItem(index.ToString());
        }

        team.ItemSelected += n =>
        {
            if (_session.IsHost)
                _session.SetTeam(i, (int)n);
            else
                _session.RequestTeam((int)n);
        };
        position.ItemSelected += n => _session.SwapStart(i, (int)n);

        var color = new OptionButton { FitToLongestItem = false };

        for (int c = 0; c < ColorsByName.Length; c++)
        {
            using var swatch = Image.CreateEmpty(20, 16, false, Image.Format.Rgba8);
            swatch.Fill(FactionColors.Swatch(c));
            color.AddIconItem(ImageTexture.CreateFromImage(swatch), "");
            color.GetPopup().SetItemTooltip(c, Tr("LOBBY_" + ColorsByName[c]));
        }

        color.ItemSelected += n => _session.Choose(LobbyChoice.Color, (int)n, i);

        var state = new Label();
        var ping = new Label { CustomMinimumSize = new Vector2(63, 0) };

        foreach (var item in new Control[] { name, kind, team, color, position, state, ping })
        {
            item.AddThemeFontSizeOverride("font_size", 15);
            grid.AddChild(item);
        }

        return new Seat(name, kind, team, color, position, state, ping);
    }

    private void Refresh()
    {
        if (_session.InMatch || _session.Slots.Count != _seats.Count)
            return;

        _refreshing = true;

        var slots = _session.Slots;
        var options = _session.Options;
        bool defense = _session.Mode == MatchMode.Defense;
        int own = Own, occupied = slots.Count(s => s.Kind != NetSlotKind.Empty);
        ShowOptions(options, defense);
        _map.ShowWorld(_session, occupied);

        for (int i = 0; i < _seats.Count; i++)
            ShowSeat(i, own, occupied);

        ShowReadiness(own);
        _refreshing = false;
        _untilPing = 0;
    }

    private void ShowOptions(MatchOptions options, bool defense)
    {
        _mode.Selected = (int)_session.Mode;
        _preset.Selected = (int)options.Preset;
        _preset.SetItemDisabled((int)MatchPreset.Royale, defense);
        _preset.SetItemDisabled((int)MatchPreset.Siege, defense);
        _hidden.ButtonPressed = options.HideStarts;
        _rules.Text = Tr("PRESET_" + Presets[(int)options.Preset] + "_HINT");

        if (defense)
            _rules.Text = Tr("LOBBY_COOP") + "  " + (options.Preset == MatchPreset.Classic ? "" : _rules.Text);

        _sandbox.Visible = options.Preset == MatchPreset.Sandbox;
        _gold.Value = options.SandboxGold;
        _cap.Value = options.ExtraCap;
        _free.ButtonPressed = options.FreeUpkeep;

        // A successful vote can replace the seed while the host is typing. Do not restore the old seed on blur.
        if (!_seed.HasFocus() || _shownSeed != _session.MapSeed)
        {
            _shownSeed = _session.MapSeed;
            ShowMapSeed();
        }
    }

    private void ShowSeat(int i, int own, int occupied)
    {
        var slots = _session.Slots;
        var options = _session.Options;
        bool defense = _session.Mode == MatchMode.Defense;
        bool royale = options.Preset == MatchPreset.Royale;
        var row = _seats[i];
        var slot = slots[i];
        bool empty = slot.Kind == NetSlotKind.Empty;
        row.Name.Text = empty ? "—" : slot.Kind == NetSlotKind.Bot ? Tr("NET_BOT") : slot.Name;
        row.Name.TooltipText = row.Name.Text;
        row.Name.Modulate = i == own ? UiPalette.Highlight : UiPalette.Text;
        row.Kind.Selected = slot.Kind switch
        {
            NetSlotKind.Human => row.Kind.ItemCount - 1,
            NetSlotKind.Bot => 1 + Math.Max(0, Array.IndexOf(Difficulties.All, (BotDifficulty)slot.Difficulty)),
            _ => 0,
        };
        row.Kind.Disabled = !_session.IsHost || slot.Kind == NetSlotKind.Human || defense;
        row.Team.Selected = defense ? 0 : royale ? i : slot.Team;
        row.Team.Disabled = empty || defense || royale || !(_session.IsHost || i == own);
        row.Position.Selected = empty || options.HideStarts ? -1 : slot.Position;
        row.Position.Disabled = empty || options.HideStarts || !_session.IsHost;

        for (int j = 0; j < NetSession.MaxSlots; j++)
            row.Position.SetItemDisabled(j, j >= occupied);

        row.Color.Selected = empty ? -1 : slot.Color;
        row.Color.Disabled = empty || !(_session.IsHost || i == own);

        for (int j = 0; j < ColorsByName.Length; j++)
            row.Color.SetItemDisabled(j, slots.Any(s => s.Kind != NetSlotKind.Empty && s.Color == j && s != slot));

        row.State.Text = empty ? "" : Tr(slot.Ready ? "LOBBY_READY" : "LOBBY_WAIT");
        row.State.Modulate = slot.Ready ? UiPalette.Friendly : UiPalette.TextMuted;
    }

    private void ShowReadiness(int own)
    {
        var slots = _session.Slots;
        int humans = slots.Count(s => s.Kind == NetSlotKind.Human);
        _vote.Text = string.Format(Tr("LOBBY_VOTE"), slots.Count(s => s.Reroll), humans);
        _vote.Modulate = own >= 0 && slots[own].Reroll ? UiPalette.Friendly : Colors.White;
        _ready.Disabled = _vote.Disabled = own < 0;
        _ready.Text = Tr(own >= 0 && slots[own].Ready ? "LOBBY_UNREADY" : "LOBBY_READY");
        _start.Disabled = !_session.CanStart || _session.Countdown > 0;
        _hint.Text = _session.Countdown switch
        {
            > 0 => string.Format(Tr("LOBBY_COUNTDOWN"), _session.Countdown),
            _ when !_session.ValidTeams => Tr(_session.Options.Preset == MatchPreset.Siege ? "LOBBY_TWO_SIDES" : "NET_NEED_TWO_TEAMS"),
            _ => string.Format(Tr("LOBBY_TOTAL"), slots.Count(s => s.Ready && s.Kind == NetSlotKind.Human), humans),
        };
        _hint.Modulate = _session.Countdown > 0 ? UiPalette.Highlight : UiPalette.Text;
    }

    private static IEnumerable<string> LocalAddresses() => LanDiscovery.LocalAddresses().DefaultIfEmpty("127.0.0.1");
}
