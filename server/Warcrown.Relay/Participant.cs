using System.Net.WebSockets;
using Warcrown.Online;

namespace Warcrown.Relay;

internal sealed class Participant(WebSocket socket, RoomRegistry rooms)
{
    private readonly PacketQueue _outbox = new(8 * 1024 * 1024, shared: rooms.OutgoingBytes);

    public string Code { get; set; } = "";
    public int Id { get; set; }

    public void Send(RelayPacket packet)
    {
        if (!_outbox.TryWrite(packet))
            Finish(RelayError.Busy);
    }

    public void Finish(RelayError? error = null)
    {
        if (error.HasValue)
            _outbox.TryWrite(RelayPacket.Error(error.Value));

        _outbox.Complete();
    }

    public async Task RunAsync(CancellationToken aborted, CancellationToken shutdown)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(aborted, shutdown);
        var read = ReadAsync(stop.Token);
        var write = WriteAsync(stop.Token);

        try
        {
            await Task.WhenAny(read, write);
            Finish();

            // Drain any queued game rejection before closing a guest's connection.
            stop.CancelAfter(TimeSpan.FromSeconds(2));
            await write;

            // Let the client receive the final message before disposing its socket. Cancelling an
            // outstanding ReceiveAsync immediately can reset TCP while the close frame is in flight.
            if (socket.State == WebSocketState.CloseSent)
            {
                if (!read.IsCompleted)
                    await read;

                var tail = new byte[256];
                while (socket.State == WebSocketState.CloseSent)
                    await socket.ReceiveAsync(tail, stop.Token);
            }
        }
        finally
        {
            stop.Cancel();

            try
            {
                await read;
            }
            finally
            {
                rooms.Leave(this);

                // A failed send can leave undelivered data charged to the global budget.
                while (_outbox.TryRead(out _))
                { }
            }
        }
    }

    private async Task ReadAsync(CancellationToken stop)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var buffer = new byte[RelayPacket.MaxSize];

        try
        {
            idle.CancelAfter(TimeSpan.FromSeconds(6));
            if (await RelayPacket.ReadAsync(socket, buffer, idle.Token) is not { } hello)
                return;

            if (rooms.Enter(this, hello) is { } error)
            {
                Finish(error);
                return;
            }

            // Hosts also upload replay batches to returning guests.
            int maxBytes = Id == 1 ? 12 * 1024 * 1024 : 512 * 1024;
            int bytes = 0;
            int packets = 0;
            long reset = Environment.TickCount64 + 1000;

            while (!stop.IsCancellationRequested)
            {
                idle.CancelAfter(TimeSpan.FromSeconds(12));
                if (await RelayPacket.ReadAsync(socket, buffer, idle.Token) is not { } packet)
                    return;

                if (Environment.TickCount64 >= reset)
                {
                    reset = Environment.TickCount64 + 1000;
                    bytes = packets = 0;
                }

                bytes += packet.Data.Length;
                if (++packets > 1024 || bytes > maxBytes || !rooms.Forward(this, packet))
                {
                    Finish(RelayError.Invalid);
                    return;
                }
            }
        }
        catch (InvalidDataException)
        {
            Finish(RelayError.Invalid);
        }
    }

    private async Task WriteAsync(CancellationToken stop)
    {
        var buffer = new byte[RelayPacket.MaxSize];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);

        while (await _outbox.WaitAsync(stop))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(6));

            while (_outbox.TryRead(out var packet))
                await packet.SendAsync(socket, buffer, timeout.Token);

            timeout.CancelAfter(Timeout.Infinite);
        }

        if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", stop);
    }
}
