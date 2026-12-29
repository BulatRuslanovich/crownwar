using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Warcrown.Net;
using Warcrown.Online;

namespace Warcrown.UI;

public partial class NetMenu
{
    private const string SettingsPath = "user://rooms.cfg";
    private const int CacheLifetimeSeconds = 24 * 60 * 60;

    private bool _internet;
    private bool _onlineSave;
    private string _roomText = "";
    private string _ipText = "";
    private Control _columns = null!;
    private Button _onlineTab = null!;
    private Button _lanTab = null!;
    private Button _paste = null!;
    private Button _server = null!;
    private Control _serverRow = null!;
    private LineEdit _endpoint = null!;
    private Button _resetServer = null!;

    private readonly CancellationTokenSource _leaving = new();
    private string? _portableServer;
    private Uri? _cachedServer;
    private long _lastCheck;
    private string _source = "";

    private string? ExplicitServer => string.IsNullOrWhiteSpace(_endpoint.Text) ? _portableServer : _endpoint.Text;

    public override void _ExitTree()
    {
        _leaving.Cancel();
        _leaving.Dispose();
    }

    private void ConfigureModes(Control rows)
    {
        _onlineTab = rows.GetNode<Button>("Modes/Online");
        _lanTab = rows.GetNode<Button>("Modes/Local");
        _paste = rows.GetNode<Button>("AddressRow/Paste");
        _server = rows.GetNode<Button>("Server");
        _serverRow = rows.GetNode<Control>("ServerRow");
        _endpoint = _serverRow.GetNode<LineEdit>("Endpoint");
        _resetServer = _serverRow.GetNode<Button>("Default");

        var config = new ConfigFile();
        config.Load(SettingsPath);
        _source = ProjectSettings.GetSetting("network/warcrown/server_file_url", "").AsString();

        string directory = OS.HasFeature("editor")
            ? ProjectSettings.GlobalizePath("res://")
            : Path.GetDirectoryName(OS.GetExecutablePath())!;
        _portableServer = RelaySettings.ReadOverride(directory, System.Environment.GetEnvironmentVariable("WARCROWN_RELAY"));
        _endpoint.Text = (string)config.GetValue("network", "server", "");

        if (config.GetValue("cache", "source", "").AsString() == _source && _source.Length > 0)
        {
            _cachedServer = RelaySettings.ParseRelease(config.GetValue("cache", "server", "").AsString());
            _lastCheck = config.GetValue("cache", "checked", 0).AsInt64();
        }

        if (RejoinStore.LastRoom() is { } last && last.Server == SelectedServer())
            _roomText = last.DisplayCode;

        _onlineTab.Pressed += () => SelectMode(true);
        _lanTab.Pressed += () => SelectMode(false);
        _paste.Pressed += PasteInvitation;
        _server.Toggled += open =>
        {
            _serverRow.Visible = _internet && open;
            if (!open)
                SaveMode();
        };

        _endpoint.TextSubmitted += _ =>
        {
            if (ExplicitServer != null && SelectedServer() == null)
                ServerError("NET_BAD_SERVER");
            else
            {
                _server.ButtonPressed = false;
                _server.GrabFocus();
                _status.Text = "";
            }
        };
        _endpoint.TextChanged += _ => ShowServer();
        _resetServer.Pressed += () =>
        {
            _endpoint.Text = "";
            _lastCheck = 0;
            ShowServer();
            SaveMode();
        };

        _address.TextChanged += text =>
        {
            if (_internet && text.Contains('#') && RoomAddress.Parse("", text) is { } room)
                ShowRoom(room);
        };

        SelectMode((bool)config.GetValue("network", "online", true), initial: true);
    }

    private void SelectMode(bool internet, bool initial = false)
    {
        if (!initial)
        {
            if (_internet)
                _roomText = _address.Text;
            else
                _ipText = _address.Text;

            _status.Text = "";
        }

        _internet = internet;
        _onlineTab.ButtonPressed = internet;
        _lanTab.ButtonPressed = !internet;
        _paste.Visible = _server.Visible = internet;
        _serverRow.Visible = internet && _server.ButtonPressed;
        _address.Text = internet ? _roomText : _ipText;
        _address.PlaceholderText = Tr(internet ? "NET_ROOM_CODE_HINT" : "NET_ADDRESS_HINT");
        _host.Text = internet ? "NET_CREATE_ROOM" : "NET_HOST_GAME";

        var rows = GetNode<Control>("Center/Panel/Rows");
        rows.GetNode<Control>("RoomHint").Visible = internet;
        rows.GetNode<Control>("Browser").Visible = !internet;
        rows.GetNode<Control>("List").Visible = !internet;
        _columns.Visible = !internet;
        if (_resume != null)
            _resume.Visible = internet == _onlineSave;

        if (internet)
        {
            _discovery.Stop();
            ShowServer();
        }
        else
        {
            _discovery.Listen(_known);
            RefreshGames();
        }

        if (!initial)
            SaveMode();
    }

    private void SaveMode()
    {
        var config = new ConfigFile();
        config.SetValue("network", "online", _internet);
        config.SetValue("network", "server", RoomAddress.ParseServer(_endpoint.Text)?.AbsoluteUri ?? "");

        if (_cachedServer != null)
        {
            config.SetValue("cache", "source", _source);
            config.SetValue("cache", "server", _cachedServer.AbsoluteUri);
            config.SetValue("cache", "checked", _lastCheck);
        }

        config.Save(SettingsPath);
    }

    private Uri? SelectedServer() => ExplicitServer is { } address ? RoomAddress.ParseServer(address) : _cachedServer;

    private void ShowServer()
    {
        var server = SelectedServer();
        _server.Text = server != null ? string.Format(Tr("NET_RELAY"), server.Authority)
            : ExplicitServer != null ? Tr("NET_BAD_SERVER") : Tr("NET_SERVER_AUTO");

        _endpoint.PlaceholderText = _portableServer ?? Tr("NET_SERVER_HINT");
        _server.TooltipText = Tr("NET_SERVER_CHANGE");
    }

    private void ShowRoom(RoomAddress room)
    {
        // An invitation always chooses its own server, even when the automatic cache has expired.
        _endpoint.Text = room.Server.AbsoluteUri;

        _address.Text = room.DisplayCode;
        _address.CaretColumn = _address.Text.Length;
        ShowServer();
    }

    private void PasteInvitation()
    {
        string text = DisplayServer.ClipboardGet().Trim();
        if (RoomAddress.Parse("", text) is { } room)
            ShowRoom(room);
        else if (RoomAddress.NormalizeCode(text) is { } code)
            _address.Text = code;
        else
        {
            _status.Text = Tr("NET_BAD_ROOM");
            _address.GrabFocus();
            return;
        }

        _status.Text = "";
        _join.GrabFocus();
    }

    private void JoinRoom(string text)
    {
        if (RoomAddress.Parse("", text) is { } invitation)
        {
            ShowRoom(invitation);
            text = invitation.Code;
        }

        if (RoomAddress.NormalizeCode(text) is not { } code)
        {
            _address.GrabFocus();
            _status.Text = Tr("NET_BAD_ROOM");
            return;
        }

        _ = ConnectRoomAsync(code, null);
    }

    private async Task ConnectRoomAsync(string? code, Sim.Net.SavedMatch? save)
    {
        SetConnecting(true);
        var server = SelectedServer();

        long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - _lastCheck;

        if (ExplicitServer == null && (server == null || age is < 0 or >= CacheLifetimeSeconds))
        {
            _status.Text = Tr("NET_SERVER_CHECK");
            var stop = _leaving.Token;
            var latest = await RelaySettings.FromReleaseAsync(_source, stop);

            if (stop.IsCancellationRequested)
                return;

            if (latest != null)
            {
                _cachedServer = server = latest;
                _lastCheck = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                ShowServer();
            }
        }

        if (server == null)
        {
            ServerError(ExplicitServer == null ? "NET_SERVER_REQUIRED" : "NET_BAD_SERVER");
            return;
        }

        if (code != null)
        {
            var room = new RoomAddress(server, code);
            _address.Text = room.DisplayCode;
            _session.JoinOnline(room, SaveName());
            _status.Text = string.Format(Tr("NET_CONNECTING"), room.DisplayCode);
        }
        else
        {
            if (!_session.HostOnline(server, SaveName(), save))
            {
                ServerError("NET_SAVE_SERVER");
                return;
            }

            _status.Text = Tr("NET_ROOM_CREATING");
        }

        SaveMode();
    }

    private void ServerError(string key)
    {
        SetConnecting(false);
        _server.ButtonPressed = true;
        _endpoint.GrabFocus();
        _status.Text = Tr(key);
    }
}
