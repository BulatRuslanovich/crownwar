using System.Buffers.Binary;
using System.Net.WebSockets;

namespace Warcrown.Online;

public enum RelayKind : byte
{
    Create = 1, Join, Welcome, Joined, Left, Game, Replay, Kick, Error, Ping, Pong
}

public enum RelayError
{
    Disconnected = 1, Missing, Full, InUse, Busy, HostLeft, Invalid
}

/// <summary>One binary WebSocket message. Peer is the destination on send and the verified sender on receipt.</summary>
public readonly record struct RelayPacket(RelayKind Kind, int Peer, ReadOnlyMemory<byte> Data = default)
{
    public const string Protocol = "warcrown.v1";
    public const int MaxData = 64 * 1024;
    private const int HeaderSize = 1 + sizeof(int);
    public const int MaxSize = HeaderSize + MaxData;

    public static RelayPacket Error(RelayError error) => new(RelayKind.Error, (int)error);

    public ValueTask SendAsync(WebSocket socket, Memory<byte> buffer, CancellationToken stop)
    {
        if (Data.Length > MaxData)
            throw new InvalidDataException();

        buffer.Span[0] = (byte)Kind;
        BinaryPrimitives.WriteInt32LittleEndian(buffer.Span[1..], Peer);
        Data.CopyTo(buffer[HeaderSize..]);

        return socket.SendAsync(buffer[..(HeaderSize + Data.Length)], WebSocketMessageType.Binary, true, stop);
    }

    public static async ValueTask<RelayPacket?> ReadAsync(WebSocket socket, Memory<byte> buffer, CancellationToken stop)
    {
        int used = 0;

        while (true)
        {
            var part = await socket.ReceiveAsync(buffer[used..], stop);
            if (part.MessageType == WebSocketMessageType.Close)
                return null;

            if (part.MessageType != WebSocketMessageType.Binary)
                throw new InvalidDataException();

            used += part.Count;
            if (part.EndOfMessage)
                break;

            if (used >= MaxSize)
                throw new InvalidDataException();
        }

        if (used < HeaderSize || used > MaxSize)
            throw new InvalidDataException();

        var kind = (RelayKind)buffer.Span[0];
        int peer = BinaryPrimitives.ReadInt32LittleEndian(buffer.Span[1..]);
        return new RelayPacket(kind, peer, buffer[HeaderSize..used].ToArray());
    }
}
