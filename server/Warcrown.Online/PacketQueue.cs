using System.Threading.Channels;

namespace Warcrown.Online;

/// <summary>A shared limit keeps the relay within its memory budget when several guests fall behind.</summary>
public sealed class QueueBudget(int capacity)
{
    private int _used;

    internal bool Reserve(int bytes)
    {
        if (Interlocked.Add(ref _used, bytes) <= capacity)
            return true;

        Release(bytes);
        return false;
    }

    internal void Release(int bytes) => Interlocked.Add(ref _used, -bytes);
}

/// <summary>Single consumer. Bound both the many small live frames and the much larger replay batches.</summary>
public sealed class PacketQueue(int maxBytes, int maxPackets = 2048, QueueBudget? shared = null)
{
    private readonly Channel<RelayPacket> _channel = Channel.CreateBounded<RelayPacket>(
        new BoundedChannelOptions(maxPackets) { SingleReader = true });

    private readonly QueueBudget _local = new(maxBytes);

    public bool TryWrite(RelayPacket packet)
    {
        int size = packet.Data.Length;
        if (!_local.Reserve(size))
            return false;

        if (shared == null || shared.Reserve(size))
        {
            if (_channel.Writer.TryWrite(packet))
                return true;

            shared?.Release(size);
        }

        _local.Release(size);
        return false;
    }

    public bool TryRead(out RelayPacket packet)
    {
        if (!_channel.Reader.TryRead(out packet))
            return false;

        _local.Release(packet.Data.Length);
        shared?.Release(packet.Data.Length);
        return true;
    }

    public ValueTask<bool> WaitAsync(CancellationToken stop) => _channel.Reader.WaitToReadAsync(stop);

    public void Complete() => _channel.Writer.TryComplete();
}
