using System.Text;
using Warcrown.Online;

namespace Warcrown.Relay;

/// <summary>One host plus up to three guests. Only queue operations happen under the lock, never socket I/O.</summary>
internal sealed class RoomRegistry
{
    private readonly Dictionary<string, Room> _rooms = new();
    private readonly Lock _gate = new();

    public QueueBudget OutgoingBytes { get; } = new(96 * 1024 * 1024);

    private sealed class Room
    {
        public int NextGuestId = 2;
        public readonly Dictionary<int, Participant> Peers = new();
    }

    public RelayError? Enter(Participant player, RelayPacket hello)
    {
        if (hello.Peer != 0)
            return RelayError.Invalid;

        lock (_gate)
        {
            string code;
            Room room;
            int id;

            if (hello.Kind == RelayKind.Create && hello.Data.Length == RoomAddress.KeySize)
            {
                code = RoomAddress.CodeFromKey(hello.Data.Span);
                room = new Room();

                if (!_rooms.TryAdd(code, room))
                    return RelayError.InUse;

                id = 1;
            }
            else if (hello.Kind == RelayKind.Join && hello.Data.Length == RoomAddress.CodeLength)
            {
                code = Encoding.ASCII.GetString(hello.Data.Span);

                if (RoomAddress.NormalizeCode(code) != code)
                    return RelayError.Invalid;

                if (!_rooms.TryGetValue(code, out var existing))
                    return RelayError.Missing;

                room = existing;
                if (room.Peers.Count >= 4)
                    return RelayError.Full;

                id = room.NextGuestId++;
            }
            else
                return RelayError.Invalid;

            player.Code = code;
            player.Id = id;
            room.Peers.Add(id, player);
            player.Send(new RelayPacket(RelayKind.Welcome, id, Encoding.ASCII.GetBytes(code)));

            if (id != 1)
                room.Peers[1].Send(new RelayPacket(RelayKind.Joined, id));

            return null;
        }
    }

    public bool Forward(Participant from, RelayPacket message)
    {
        lock (_gate)
        {
            if (!_rooms.TryGetValue(from.Code, out var room) || room.Peers.GetValueOrDefault(from.Id) != from)
                return false;

            int target = message.Peer;

            if (message.Kind == RelayKind.Ping && target == 0 && message.Data.Length == sizeof(long))
            {
                from.Send(message with { Kind = RelayKind.Pong });
                return true;
            }

            // Guests never address one another, broadcast, or choose the sender id.
            if (from.Id == 1 ? target <= 1 : target != 1)
                return false;

            bool valid = message.Kind switch
            {
                RelayKind.Game => !message.Data.IsEmpty,
                RelayKind.Replay => from.Id == 1 && !message.Data.IsEmpty,
                RelayKind.Kick => from.Id == 1 && message.Data.IsEmpty,
                RelayKind.Ping or RelayKind.Pong => message.Data.Length == sizeof(long),
                _ => false
            };

            if (!valid)
                return false;

            if (!room.Peers.TryGetValue(target, out var to))
                return true; // A frame or ping crossed a disconnect.

            if (message.Kind == RelayKind.Kick)
                RemoveGuest(room, to);
            else
                to.Send(message with { Peer = from.Id });

            return true;
        }
    }

    public void Leave(Participant player)
    {
        lock (_gate)
        {
            // The previous room may be shutting down while the host already resumed the same save.
            if (!_rooms.TryGetValue(player.Code, out var room) || room.Peers.GetValueOrDefault(player.Id) != player)
                return;

            if (player.Id != 1)
            {
                RemoveGuest(room, player);
                return;
            }

            _rooms.Remove(player.Code);
            foreach (var guest in room.Peers.Values)
            {
                if (guest != player)
                    guest.Finish(RelayError.HostLeft);
            }
        }
    }

    private static void RemoveGuest(Room room, Participant guest)
    {
        room.Peers.Remove(guest.Id);
        guest.Finish();
        room.Peers[1].Send(new RelayPacket(RelayKind.Left, guest.Id));
    }
}
