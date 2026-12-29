using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Warcrown.Online;
using Warcrown.Sim.Net;
using RandomNumberGenerator = System.Security.Cryptography.RandomNumberGenerator;

namespace Warcrown.Net;

/// <summary>Drains WebSocket events on the game thread using the same lobby and lockstep code as LAN.</summary>
public partial class NetSession
{
    private const double OnlineConnectTimeout = 12.0;
    private const int PacketsPerPoll = 1024;

    private RelayClient? _online;
    private int _onlineId;
    private byte[]? _roomKey;
    private SavedMatch? _pendingSave;
    private IEnumerator<ReadOnlyMemory<byte>>? _replay;

    public RoomAddress? Room => _online?.Room;

    public bool HostOnline(Uri server, string playerName, SavedMatch? save = null)
    {
        byte[]? key = save == null
            ? RandomNumberGenerator.GetBytes(RoomAddress.KeySize)
            : RoomAddress.SavedKey(server, save.Start.RejoinToken);

        if (key == null)
            return false;

        Close();
        IsHost = true;
        _localName = Trim(playerName);
        _pendingSave = save;
        _roomKey = key;
        _online = RelayClient.Host(server, key);
        return true;
    }

    public void JoinOnline(RoomAddress room, string playerName, ReturnTarget? retry = null)
    {
        Close();
        _address = room.Invitation;
        _localName = Trim(playerName);
        _retry = retry;
        _online = RelayClient.Join(room);
    }

    private void CloseOnline()
    {
        _online?.Dispose();
        _online = null;
        _onlineId = 0;
        _roomKey = null;
        _pendingSave = null;
        _replay?.Dispose();
        _replay = null;
    }

    private string CreatePlayerToken(int peer)
    {
        if (peer == 1 && Room != null && _roomKey != null)
            return RoomAddress.ForSave(Room.Server, _roomKey);

        return Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    }

    private void PollOnline(RelayClient client)
    {
        // A resumed host must install its match driver before processing a guest's rejoin request.
        if (InMatch && IsHost && PlayerRejoining == null)
            return;

        try
        {
            for (int i = 0; i < PacketsPerPoll && client == _online; i++)
            {
                if (_replay != null)
                {
                    if (_replay.MoveNext())
                    {
                        ReadPacket(1, _replay.Current, replay: true);
                        continue;
                    }

                    _replay.Dispose();
                    _replay = null;
                }

                if (!client.TryReceive(out var packet))
                    return;

                switch (packet.Kind)
                {
                    case RelayKind.Welcome when _onlineId == 0 && IsHost == (packet.Peer == 1):
                        _onlineId = packet.Peer;

                        if (!IsHost)
                        {
                            OnPeerConnected(1);
                            break;
                        }

                        SetUpHost(_localName);
                        if (_pendingSave != null)
                        {
                            var save = _pendingSave;
                            _pendingSave = null;
                            ResumeMatch(save);
                            return;
                        }

                        LobbyUpdated?.Invoke();
                        break;

                    case RelayKind.Joined when IsHost && packet.Peer > 1:
                        OnPeerConnected(packet.Peer);
                        break;

                    case RelayKind.Left when IsHost && packet.Peer > 1:
                        OnPeerDisconnected(packet.Peer);
                        break;

                    case RelayKind.Game when IsHost ? packet.Peer > 1 : packet.Peer == 1:
                        ReadPacket(packet.Peer, packet.Data);
                        break;

                    case RelayKind.Replay when !IsHost && !InMatch && packet.Peer == 1:
                        _replay = ReplayBatch.Unpack(packet.Data).GetEnumerator();
                        break;

                    case RelayKind.Error:
                        Fail(RoomFailure((RelayError)packet.Peer));
                        return;

                    default:
                        Fail("NET_ROOM_INVALID");
                        return;
                }
            }
        }
        catch (InvalidDataException)
        {
            Fail("NET_ROOM_INVALID");
        }
    }

    private string RoomFailure(RelayError error) => error switch
    {
        RelayError.Missing => "NET_ROOM_MISSING",
        RelayError.Full => "NET_REJECT_FULL",
        RelayError.InUse => "NET_ROOM_IN_USE",
        RelayError.Busy => "NET_ROOM_BUSY",
        RelayError.Invalid => "NET_ROOM_INVALID",
        RelayError.HostLeft => InMatch ? "NET_HOST_LEFT" : "NET_HOST_CLOSED",
        _ when InMatch && !IsHost => "NET_HOST_LEFT",
        _ => "NET_ROOM_UNAVAILABLE"
    };
}
