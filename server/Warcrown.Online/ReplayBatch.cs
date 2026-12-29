using System.Buffers.Binary;

namespace Warcrown.Online;

/// <summary>Pack history into a few ordered messages without affecting the live frame format.</summary>
public static class ReplayBatch
{
    public static IEnumerable<RelayPacket> Pack(int peer, IEnumerable<byte[]> frames)
    {
        var buffer = new byte[RelayPacket.MaxData];
        int count = 0;

        foreach (byte[] frame in frames)
        {
            if (frame.Length is 0 or > RelayPacket.MaxData)
                throw new InvalidDataException();

            int size = sizeof(int) + frame.Length;
            if (count > 0 && count + size > buffer.Length)
            {
                yield return new RelayPacket(RelayKind.Replay, peer, buffer.AsMemory(0, count));
                buffer = new byte[RelayPacket.MaxData];
                count = 0;
            }

            if (size > buffer.Length)
            {
                yield return new RelayPacket(RelayKind.Game, peer, frame);
                continue;
            }

            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(count), frame.Length);
            frame.CopyTo(buffer, count + sizeof(int));
            count += size;
        }

        if (count > 0)
            yield return new RelayPacket(RelayKind.Replay, peer, buffer.AsMemory(0, count).ToArray());
    }

    public static IEnumerable<ReadOnlyMemory<byte>> Unpack(ReadOnlyMemory<byte> batch)
    {
        if (batch.IsEmpty)
            throw new InvalidDataException();

        while (!batch.IsEmpty)
        {
            if (batch.Length < sizeof(int))
                throw new InvalidDataException();

            int length = BinaryPrimitives.ReadInt32LittleEndian(batch.Span);
            batch = batch[sizeof(int)..];
            if (length <= 0 || length > batch.Length)
                throw new InvalidDataException();

            yield return batch[..length];
            batch = batch[length..];
        }
    }
}
