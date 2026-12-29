using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Warcrown.Core;
using Warcrown.Online;
using Warcrown.Sim.AI;
using Warcrown.Sim.Core;
using Warcrown.Sim.Net;

namespace Warcrown.Net;

/// <summary>
/// A network game from lobby to the end of the match over LAN or an Internet room.
/// The host owns the lobby: it assigns slots to joining players, lets them pick teams, adds bots and
/// starts the match. During the match this node only carries lockstep messages (see <see cref="NetMatchDriver"/>).
/// Peer id 1 is always the host.
/// </summary>
public partial class NetSession : Node
{
    public const int GamePort = 47800;
    public const int MaxSlots = 4;
    private const double ConnectTimeout = 6.0;
    private const double ReplayTimeout = 60.0;
    private const int PeerTimeoutLimit = 32;
    private const int PeerTimeoutMinMs = 3000;
    private const int PeerTimeoutMaxMs = 8000;

    private ENetMultiplayerPeer? _peer;
    private LanDiscovery? _discovery;
    private string _localName = "";
    private bool _helloSent;
    private bool _accepted;
    private string _address = "";
    public sealed record ReturnTarget(string Address, string Name, int Seed, string Token);
    public ReturnTarget? LostMatch { get; private set; }
    private ReturnTarget? _retry;
    private double _connectingFor;
    private readonly HashSet<int> _greeted = new();
    private readonly Dictionary<int, int> _factionOfPeer = new();

    /// <summary>Host, during the match: each human faction's rejoin key and player name.</summary>
    private readonly Dictionary<int, (string Token, string Name)> _players = new();

    /// <summary>Host, during the match: human factions whose player is gone (a bot plays them) and may come back.</summary>
    private readonly HashSet<int> _departed = new();

    /// <summary>Client: lockstep messages that arrived before the match (and its driver) was set up.</summary>
    private readonly List<NetMessage> _early = new();

    internal bool LocalTest { get; set; }
    public bool IsHost { get; private set; }
    public bool InMatch { get; private set; }
    public int LocalPeerId => _peer?.GetUniqueId() ?? _onlineId;
    private bool Connected => _peer != null || _online != null;

    /// <summary>The lobby as the host sees it (clients receive copies).</summary>
    public List<NetSlot> Slots { get; private set; } = new();

    /// <summary>The mode the host picked for the match (clients receive it with the lobby).</summary>
    public MatchMode Mode { get; private set; }

    public event Action? LobbyUpdated;

    /// <summary>The match is starting; the message carries this machine's faction.</summary>
    public event Action<StartMessage>? MatchStarting;

    /// <summary>The session failed or was closed by the other side; the argument is a translation key.</summary>
    public event Action<string>? Failed;

    /// <summary>Lockstep traffic during the match: (sender peer id, message).</summary>
    public event Action<int, NetMessage>? MessageReceived;

    /// <summary>Host only: a player left mid-match; the argument is their faction.</summary>
    public event Action<int>? PlayerLeftMatch;

    /// <summary>Host only: a player who had left is back (peer id, faction) and must be sent the match so far.</summary>
    public event Action<int, int>? PlayerRejoining;

    /// <summary>Host: the seed and factions the match started with, for players who rejoin.</summary>
    public StartMessage? StartedWith { get; private set; }

    /// <summary>Host: the saved match this session brought back after a crash (its driver replays these frames).</summary>
    public SavedMatch? Resumed { get; private set; }

    /// <summary>Host, during the match: every human player (faction, rejoin key, name), for the save.</summary>
    public IEnumerable<SavedPlayer> MatchPlayers => _players.Select(p => new SavedPlayer(p.Key, p.Value.Token, p.Value.Name));

    /// <summary>Host: the name of the player at a peer (the host's own for peer 1).</summary>
    public string NameOfPeer(int peerId) =>
        peerId == 1 ? _localName
        : _factionOfPeer.TryGetValue(peerId, out int faction) && _players.TryGetValue(faction, out var p) ? p.Name
        : "?";

    public bool CanAnswerSearch => _discovery?.IsListening == true;

    public Error Host(string playerName)
    {
        Close();
        _peer = new ENetMultiplayerPeer();

        if (LocalTest)
            _peer.SetBindIP("127.0.0.1");

        var error = _peer.CreateServer(GamePort, MaxSlots - 1, ChannelCount);

        if (error != Error.Ok)
        {
            _peer = null;
            return error;
        }

        Wire();
        SetUpHost(playerName);

        if (LocalTest)
        {
            LobbyUpdated?.Invoke();
            return Error.Ok;
        }

        _discovery = new LanDiscovery();
        AddChild(_discovery);

        // Announced in the lobby (free slots) and during the match (places of players who dropped out).
        _discovery.Announce(() => InMatch
            ? (_localName, _players.Count - _departed.Count, _departed.Count, true,
                StartedWith?.Mode ?? Mode, StartedWith?.Slots.Count(s => s.Kind == NetSlotKind.Bot) ?? 0)
            : (_localName, Slots.Count(s => s.Kind == NetSlotKind.Human), Slots.Count(s => s.Kind == NetSlotKind.Empty),
                false, Mode, Slots.Count(s => s.Kind == NetSlotKind.Bot)));
        LobbyUpdated?.Invoke();

        return Error.Ok;
    }

    private void SetUpHost(string playerName)
    {
        IsHost = true;
        _accepted = true;
        _localName = Trim(playerName);
        MapSeed = (int)(GD.Randi() & int.MaxValue);
        Slots = new List<NetSlot> { new(NetSlotKind.Human, _localName, (byte)BotDifficulty.Normal, 0, 1, Color: 0, Position: 0) };

        for (int i = 1; i < MaxSlots; i++)
            Slots.Add(new NetSlot(NetSlotKind.Empty, "", (byte)BotDifficulty.Normal, (byte)i, 0, Color: (byte)i));
    }

    public Error Join(string address, string playerName, ReturnTarget? retry = null)
    {
        if (retry != null && RoomAddress.Parse("", address) is { } room)
        {
            JoinOnline(room, playerName, retry);
            return Error.Ok;
        }

        Close();
        _peer = new ENetMultiplayerPeer();

        var error = _peer.CreateClient(address.Trim(), GamePort, ChannelCount);

        if (error != Error.Ok)
        {
            _peer = null;
            return error;
        }

        Wire();
        _retry = retry;
        _address = address.Trim();
        IsHost = false;
        _localName = Trim(playerName);
        _connectingFor = 0;

        return Error.Ok;
    }

    public void Close()
    {
        if (_peer != null)
        {
            _peer.PeerConnected -= OnPeerConnected;
            _peer.PeerDisconnected -= OnPeerDisconnected;
            _peer.Close();
            _peer = null;
        }

        CloseOnline();
        _discovery?.Stop();
        _discovery?.QueueFree();
        _discovery = null;
        ResetSocial();
        Countdown = 0;
        Options = default;
        Revision = 0;
        _greeted.Clear();
        _factionOfPeer.Clear();
        _players.Clear();
        _departed.Clear();
        _early.Clear();
        ResetDelayQueue();
        _connectingFor = 0;
        StartedWith = null;
        Resumed = null;
        Slots = new List<NetSlot>();
        Mode = MatchMode.Versus;
        _helloSent = _accepted = false;
        _retry = LostMatch = null;
        IsHost = false;
        InMatch = false;
    }

    public override void _ExitTree() => Close();

    /// <summary>
    /// Receives and handles what has arrived. Runs every frame, and once more right before the match steps,
    /// so a frame that came in this frame is used now and not a frame later.
    /// </summary>
    public void Receive()
    {
        if (!Connected)
            return;

        SendDue();

        if (_online != null)
        {
            PollOnline(_online);
            return;
        }

        _peer!.Poll();
        while (_peer != null && _peer.GetAvailablePacketCount() > 0)
        {
            int from = _peer.GetPacketPeer();
            ReadPacket(from, _peer.GetPacket());
        }
    }

    public override void _Process(double delta)
    {
        Receive();
        if (!Connected)
            return;

        if (!_accepted)
        {
            _connectingFor += delta;
            double timeout = _online == null ? ConnectTimeout : OnlineConnectTimeout;
            if (_helloSent && _early.Count > 0)
                timeout = ReplayTimeout;

            if (_peer?.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Disconnected || _connectingFor > timeout)
            {
                Fail(_online == null ? "NET_CONNECT_FAILED" : "NET_ROOM_UNAVAILABLE");
                return;
            }
        }

        UpdateCountdown(delta);
        UpdateLinks(delta);
    }

    private void ReadPacket(int from, ReadOnlyMemory<byte> data, bool replay = false)
    {
        NetMessage message;

        try
        {
            message = NetCodec.DecodePacket(data);
        }
        catch (FormatException)
        {
            if (IsHost)
                DropPeer(from);
            else if (_online != null)
                Fail("NET_ROOM_INVALID");

            return;
        }

        if (replay && message is not FrameMessage)
        {
            Fail("NET_ROOM_INVALID");
            return;
        }

        // Chat and diagnostic packets can arrive while the channel carrying live inputs is stalled.
        if (!InMatch || message is InputMessage or FrameMessage or StartMessage or CaughtUpMessage)
            _lastPacket[from] = Time.GetTicksMsec();

        if (IsHost)
            HandleAsHost(from, message);
        else if (from == 1)
            HandleAsClient(message);
    }

    private void HandleAsClient(NetMessage message)
    {
        switch (message)
        {
            case LobbyMessage when _retry != null:
                Fail("NET_MATCH_CHANGED");
                break;

            case LobbyMessage lobby when !InMatch:
                AcceptHost();
                Slots = lobby.Slots.ToList();
                Mode = lobby.Mode;
                MapSeed = lobby.Seed;
                Countdown = lobby.Countdown;
                Options = lobby.Options;
                Revision = lobby.Revision;
                LobbyUpdated?.Invoke();
                break;

            case ChatMessage chat:
                ShowChat(chat);
                break;

            case LinkMessage link:
                ReceiveLink(1, link);
                break;

            case RejectMessage reject:
                Fail(reject.Reason);
                break;

            case StartMessage start when !InMatch:
                if (_retry != null && (!start.Rejoin || start.Seed != _retry.Seed || start.RejoinToken != _retry.Token))
                {
                    Fail("NET_MATCH_CHANGED");
                    break;
                }

                AcceptHost();
                StartedWith = start;
                _retry = null;
                InMatch = true;
                RejoinStore.Save(start.RejoinToken, Room); // survives a crash, so the player can come back
                MatchStarting?.Invoke(start);
                break;

            case FrameMessage or DesyncMessage or PauseMessage:
                if (MessageReceived == null)
                    _early.Add(message); // the match is still being built; its driver will ask for them
                else
                    MessageReceived.Invoke(1, message);
                break;
        }
    }

    private void AcceptHost()
    {
        if (_accepted)
            return;

        _accepted = true;

        if (_online == null)
            ServerHistory.Remember(_address);
    }

    private void Wire()
    {
        _peer!.PeerConnected += OnPeerConnected;
        _peer.PeerDisconnected += OnPeerDisconnected;
    }

    private void OnPeerConnected(long id)
    {
        // A player whose game crashed sends no goodbye: notice the silence after seconds, not ENet's default 30 s,
        // since everyone else's match stands still meanwhile.
        _peer?.GetPeer((int)id)?.SetTimeout(PeerTimeoutLimit, PeerTimeoutMinMs, PeerTimeoutMaxMs);
        _lastPacket[(int)id] = Time.GetTicksMsec();

        if (!IsHost && id == 1 && !_helloSent)
        {
            _helloSent = true;

            if (_peer != null)
                _address = _peer.GetPeer(1).GetRemoteAddress();

            Send(1, new HelloMessage(GameVersion.Network, _localName, _retry?.Token ?? RejoinStore.Load(Room)));
        }
    }

    private void OnPeerDisconnected(long id)
    {
        int peer = (int)id;

        if (!IsHost)
        {
            if (peer == 1)
                Fail(InMatch ? "NET_HOST_LEFT" : "NET_HOST_CLOSED");
            return;
        }

        _greeted.Remove(peer);
        _lastChat.Remove(peer);
        _lastPacket.Remove(peer);

        if (InMatch)
        {
            if (_factionOfPeer.Remove(peer, out int faction))
            {
                _departed.Add(faction);
                _reportedDelay.Remove(faction);
                _returning.Remove(faction);
                PlayerLeftMatch?.Invoke(faction);
            }

            return;
        }

        int slot = Slots.FindIndex(s => s.PeerId == peer);

        if (slot > 0)
        {
            Slots[slot] = new NetSlot(NetSlotKind.Empty, "", (byte)BotDifficulty.Normal, Slots[slot].Team, 0);
            LobbyChanged();
        }
    }

    private void Fail(string reasonKey)
    {
        var target = !IsHost && InMatch && StartedWith is { } start
            ? new ReturnTarget(_address, _localName, start.Seed, start.RejoinToken) : null;
        Close();
        LostMatch = target;
        Failed?.Invoke(reasonKey);
    }

    private static string Trim(string name) => PlayerNames.Sanitize(name);
}
