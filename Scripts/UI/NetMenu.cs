using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Warcrown.Core;
using Warcrown.Net;
using Warcrown.Online;

namespace Warcrown.UI;

/// <summary>
/// Create an Internet room or join a local game. <see cref="Main"/> opens the lobby when the session is ready.
/// </summary>
public partial class NetMenu : Control
{
    private const double RefreshInterval = 0.5;

    private const int MaxRetries = 4;
    private NetSession.ReturnTarget? _retry;
    private int _attempt;
    private double _retryIn;
    private Button? _resume;
    private Label _found = null!;
    private MenuButton _recent = null!;
    private string[] _known = Array.Empty<string>();
    private NetSession _session = null!;
    private string? _problemKey;
    private LanDiscovery _discovery = null!;
    private LineEdit _name = null!;
    private LineEdit _address = null!;
    private VBoxContainer _games = null!;
    private Label _empty = null!;
    private Label _status = null!;
    private Button _host = null!;
    private Button _join = null!;
    private readonly Dictionary<string, (Button Button, Label[] Cells)> _gameButtons = new();
    public bool LogDiscovery { get; set; }
    private double _sinceRefresh = RefreshInterval;

    /// <summary>Raised when the player goes back to the main menu.</summary>
    public event Action? BackRequested;

    /// <param name="problemKey">Why we came back here (connection lost, rejected...), shown as the status line.</param>
    public void Initialize(NetSession session, string? problemKey)
    {
        _session = session;
        _problemKey = problemKey;
    }

    public override void _Ready()
    {
        _name = GetNode<LineEdit>("Center/Panel/Rows/NameRow/Name");
        _address = GetNode<LineEdit>("Center/Panel/Rows/AddressRow/Address");
        _games = GetNode<VBoxContainer>("Center/Panel/Rows/List/Games");
        _empty = GetNode<Label>("Center/Panel/Rows/List/Games/Empty");
        _status = GetNode<Label>("Center/Panel/Rows/Status");
        _host = GetNode<Button>("Center/Panel/Rows/Host");
        _join = GetNode<Button>("Center/Panel/Rows/AddressRow/Join");

        _name.Text = GameSettings.Instance?.PlayerName ?? PlayerNames.Fallback;
        _status.Text = _problemKey != null ? Tr(_problemKey) : "";

        _found = GetNode<Label>("Center/Panel/Rows/Browser/FoundLabel");
        _recent = GetNode<MenuButton>("Center/Panel/Rows/Browser/Recent");
        _known = ServerHistory.Load();
        _recent.Disabled = _known.Length == 0;

        foreach (var address in _known)
            _recent.GetPopup().AddItem(address);

        _recent.GetPopup().IndexPressed += index =>
        {
            _address.Text = _known[index];
            _address.GrabFocus();
        };
        GetNode<Button>("Center/Panel/Rows/Browser/Refresh").Pressed += () =>
        {
            _discovery.Refresh();
            if (!_join.Disabled)
                _status.Text = "";
        };
        _host.Pressed += () => Host(null);

        if (MatchSaveStore.TryLoad() is { } save)
        {
            // The host's last match was cut short (a crash, or the host left): offer to bring it back.
            int minutes = save.Frames.Count / Sim.Core.Simulation.TicksPerSecond / 60;
            var resume = new Button { Text = string.Format(Tr("NET_RESUME_SAVED"), save.Start.Seed, minutes) };
            _resume = resume;
            _onlineSave = NetSession.IsOnlineSave(save);
            resume.Pressed += () => Host(save);

            var rows = GetNode<Control>("Center/Panel/Rows");
            rows.AddChild(resume);
            rows.MoveChild(resume, _host.GetIndex() + 1);
        }

        _join.Pressed += () => Join(_address.Text);
        _address.TextSubmitted += Join;
        GetNode<Button>("Center/Panel/Rows/Back").Pressed += () => BackRequested?.Invoke();

        _discovery = new LanDiscovery();
        AddChild(_discovery);
        _columns = new Control { CustomMinimumSize = new Vector2(0, 20), Modulate = new Color("e4bf79") };
        var rowsPanel = GetNode<Control>("Center/Panel/Rows");
        rowsPanel.AddChild(_columns);
        rowsPanel.MoveChild(_columns, _games.GetParent().GetIndex());

        var headings = CreateColumns(_columns);
        string[] titles = { "NET_HOST_COLUMN", "NET_MODE_COLUMN", "NET_SEATS", "NET_LATENCY", "NET_IP", "NET_STATE" };

        for (int i = 0; i < titles.Length; i++)
            headings[i].Text = titles[i];

        ConfigureModes(rowsPanel);
        _host.GrabFocus();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey { PhysicalKeycode: Key.Escape, Pressed: true, Echo: false })
            return;

        GetViewport().SetInputAsHandled();
        BackRequested?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_retry != null && _retryIn >= 0 && (_retryIn -= delta) <= 0)
        {
            _retryIn = -1;
            _attempt++;
            _status.Text = string.Format(Tr("NET_RETRY"), _address.Text, _attempt, MaxRetries);

            if (_session.Join(_retry.Address, _retry.Name, _retry) != Error.Ok)
                ShowConnectionFailure("NET_CONNECT_FAILED");
        }

        if (_internet)
            return;

        _sinceRefresh += delta;

        if (_sinceRefresh < RefreshInterval)
            return;

        _sinceRefresh = 0;
        RefreshGames();
    }

    private void SetConnecting(bool busy)
    {
        _onlineTab.Disabled = _lanTab.Disabled = _paste.Disabled = busy;
        _host.Disabled = _join.Disabled = _server.Disabled = _resetServer.Disabled = busy;
        _name.Editable = _address.Editable = _endpoint.Editable = !busy;
        _status.AddThemeColorOverride("font_color", new Color(busy ? "e4bf79" : "ff8a80"));
        _recent.Disabled = busy || _known.Length == 0;

        if (_resume != null)
            _resume.Disabled = busy;

        if (!_internet)
            RefreshGames();
    }

    public void BeginRetry(NetSession.ReturnTarget target)
    {
        _retry = target;
        var room = RoomAddress.Parse("", target.Address);
        SelectMode(room != null);
        if (room != null)
            ShowRoom(room);
        else
            _address.Text = target.Address;

        _name.Text = target.Name;
        SetConnecting(true);
        _retryIn = 1;
        _status.Text = Tr("NET_LOST");
        GetNode<Button>("Center/Panel/Rows/Back").GrabFocus();
    }

    public bool ShowConnectionFailure(string reason)
    {
        if (_retry == null)
        {
            if (!_join.Disabled)
                return false;

            SetConnecting(false);
            _status.Text = Tr(reason);
            return true;
        }

        if (_attempt >= MaxRetries || reason is "NET_MATCH_CHANGED" or "NET_REJECT_VERSION")
        {
            _retry = null;
            SetConnecting(false);
            _status.Text = Tr(reason);
        }
        else
        {
            _retryIn = Math.Min(5, 1 << _attempt);
            _status.Text = Tr("NET_LOST");
        }

        return true;
    }

    private static Label[] CreateColumns(Control parent)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        parent.AddChild(row);
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 14;
        row.OffsetRight = -14;

        return new[] { 180, 95, 98, 86, 155, 106 }.Select(width =>
        {
            var label = new Label
            {
                ClipText = true,
                MouseFilter = MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = width,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
            };
            row.AddChild(label);
            return label;
        }).ToArray();
    }

    /// <summary>Updates the found-games list in place, so a button does not vanish under the cursor.</summary>
    private void RefreshGames()
    {
        var seen = new HashSet<string>();

        foreach (var game in _discovery.Games)
        {
            string key = game.Id;
            seen.Add(key);

            if (!_gameButtons.TryGetValue(key, out var entry))
            {
                var button = new Button { CustomMinimumSize = new Vector2(0, 44) };
                button.Pressed += () =>
                {
                    if (_discovery.Games.FirstOrDefault(g => g.Id == key) is { } current)
                        Join(current.Address);
                };
                _games.AddChild(button);
                entry = _gameButtons[key] = (button, CreateColumns(button));
            }

            bool sameVersion = game.Version == GameVersion.Network;
            var (action, cells) = entry;
            action.Disabled = _join.Disabled || !sameVersion || game.FreeSlots == 0;
            cells[0].Text = game.HostName;
            cells[1].Text = game.Version.EndsWith("/1", StringComparison.Ordinal) ? "—" : Tr(Lobby.ModeKey(game.Mode));
            cells[2].Text = $"{game.Players}/{game.Players + game.FreeSlots}" + (game.Bots > 0 ? $" +{game.Bots}" : "");
            cells[3].Text = game.Ping is double ms ? string.Format(Tr("NET_PING"), ms) : "—";
            cells[3].Modulate = game.Ping switch
            {
                null => Colors.Gray,
                < 60 => new Color("9bdca8"),
                < 130 => new Color("efc37a"),
                _ => new Color("ff9188")
            };
            cells[4].Text = game.Address;
            cells[5].Text = Tr(!sameVersion ? "NET_INCOMPATIBLE"
                : game.InMatch ? game.FreeSlots > 0 ? "NET_RETURN" : "NET_GAME_RUNNING"
                : game.FreeSlots == 0 ? "NET_GAME_FULL" : game.Ping == null ? "NET_UNVERIFIED" : "NET_ENTER");
            cells[5].Modulate = action.Disabled ? Colors.LightGray : new Color("e4bf79");

            string details = string.Join("  ·  ", cells.Select(c => c.Text)) + $"  ·  {game.Version}";
            if (game.Bots > 0)
                details += $"  ·  {Tr("NET_BOTS")}: {game.Bots}";
            if (LogDiscovery && action.TooltipText != details)
                GD.Print($"[lan] {details}");

            action.TooltipText = details;
        }

        foreach (var key in new List<string>(_gameButtons.Keys))
        {
            if (seen.Contains(key))
                continue;

            _gameButtons[key].Button.QueueFree();
            _gameButtons.Remove(key);
        }

        _found.Text = $"{Tr("NET_FOUND_GAMES")} {seen.Count}";
        _empty.Visible = seen.Count == 0;
        _empty.Text = !_discovery.IsListening ? "NET_DISCOVERY_UNAVAILABLE"
            : !_discovery.CanReceiveAnnouncements ? "NET_ACTIVE_ONLY"
            : _discovery.SendFailed ? "NET_SEND_ERROR" : "NET_SEARCHING";
    }

    private string SaveName()
    {
        string name = _name.Text.Trim();

        if (GameSettings.Instance is { } settings && name.Length > 0 && name != settings.PlayerName)
        {
            settings.PlayerName = name;
            settings.Save();
        }

        return name;
    }

    private void Host(Sim.Net.SavedMatch? save)
    {
        if (_internet)
        {
            _ = ConnectRoomAsync(null, save);
            return;
        }

        // Release the discovery port before advertising the new LAN game.
        _discovery.Stop();
        string name = SaveName();
        var error = save == null ? _session.Host(name) : _session.HostResume(name, save);

        if (error != Error.Ok)
        {
            _status.Text = Tr("NET_HOST_FAILED");
            _discovery.Listen(_known);
        }
    }

    private void Join(string address)
    {
        if (_join.Disabled)
            return;

        if (_internet)
        {
            JoinRoom(address);
            return;
        }

        address = address.Trim();

        if (address.Length == 0)
        {
            _status.Text = Tr("NET_ENTER_ADDRESS");
            _address.GrabFocus();
            return;
        }

        var error = _session.Join(address, SaveName());

        if (error != Error.Ok)
        {
            _status.Text = Tr("NET_CONNECT_FAILED");
            return;
        }

        _status.Text = string.Format(Tr("NET_CONNECTING"), address);
        SetConnecting(true);
    }
}
