using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

namespace Warcrown.Online;

/// <summary>Background WebSocket I/O. Only the game thread consumes room events and changes game state.</summary>
public sealed class RelayClient : IDisposable
{
    private const int QueueBytes = 8 * 1024 * 1024;

    private readonly PacketQueue _outgoing = new(QueueBytes);
    private readonly PacketQueue _incoming = new(QueueBytes);
    private readonly ConcurrentDictionary<int, (double Rtt, double Jitter)> _links = new();
    private readonly CancellationTokenSource _stop = new();

    private int _failure;
    private RelayError _serverError;

    public RoomAddress Room { get; }
    public Task Completion { get; }

    public static RelayClient Host(Uri server, byte[] key) =>
        new(RoomAddress.FromKey(server, key), new RelayPacket(RelayKind.Create, 0, key.ToArray()));

    public static RelayClient Join(RoomAddress room) =>
        new(room, new RelayPacket(RelayKind.Join, 0, Encoding.ASCII.GetBytes(room.Code)));

    private RelayClient(RoomAddress room, RelayPacket hello)
    {
        Room = room;
        _outgoing.TryWrite(hello);
        Completion = Task.Run(RunAsync);
    }

    public bool TryReceive(out RelayPacket packet)
    {
        bool finished = Volatile.Read(ref _failure) != 0;
        if (_incoming.TryRead(out packet))
            return true;

        int failure = finished ? Interlocked.Exchange(ref _failure, 0) : 0;
        if (failure == 0)
            return false;

        packet = RelayPacket.Error((RelayError)failure);
        return true;
    }

    public (double RoundTrip, double Variance)? LinkTo(int peer) =>
        _links.TryGetValue(peer, out var link) && link.Rtt >= 0 ? link : null;

    public void Send(int peer, byte[] payload) => Queue(new RelayPacket(RelayKind.Game, peer, payload));

    public void SendHistory(int peer, IEnumerable<byte[]> frames)
    {
        foreach (var packet in ReplayBatch.Pack(peer, frames))
        {
            if (_stop.IsCancellationRequested)
                return;

            Queue(packet);
        }
    }

    public void Kick(int peer) => Queue(new RelayPacket(RelayKind.Kick, peer));

    public void Dispose() => _stop.Cancel();

    private void Queue(RelayPacket packet)
    {
        if (!_outgoing.TryWrite(packet))
            _stop.Cancel(); // Dropping one reliable frame would leave the match stalled forever.
    }

    private async Task<ClientWebSocket> ConnectAsync(HttpMessageInvoker http)
    {
        // Retry only before the room handshake. No retry can create a second seat or replay a command.
        for (int attempt = 1; ; attempt++)
        {
            _stop.Token.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(3.5));

            var socket = new ClientWebSocket();
            socket.Options.AddSubProtocol(RelayPacket.Protocol);
            socket.Options.CollectHttpResponseDetails = true;

            try
            {
                await socket.ConnectAsync(Room.Server, http, timeout.Token);
                if (socket.SubProtocol != RelayPacket.Protocol)
                    throw new InvalidDataException();

                return socket;
            }
            catch (Exception ex)
            {
                var status = socket.HttpStatusCode;
                socket.Dispose();
                if (status == System.Net.HttpStatusCode.TooManyRequests)
                    _serverError = RelayError.Busy;

                if (attempt >= 3 || status != 0 || _stop.IsCancellationRequested ||
                    ex is not (WebSocketException or HttpRequestException or OperationCanceledException))
                    throw;

                await Task.Delay(150 * attempt, _stop.Token);
            }
        }
    }

    private async Task RunAsync()
    {
        using var http = new HttpMessageInvoker(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(3)
        });

        RelayError failure = RelayError.Disconnected;

        try
        {
            using var socket = await ConnectAsync(http);
            var read = ReceiveAsync(socket);
            var write = SendAsync(socket);
            var heartbeat = HeartbeatAsync();

            await Task.WhenAny(read, write, heartbeat);
            _stop.Cancel();
            await Task.WhenAll(read, write, heartbeat);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is WebSocketException or HttpRequestException or IOException or InvalidDataException)
        {
            failure = ex is InvalidDataException ? RelayError.Invalid : RelayError.Disconnected;
        }
        finally
        {
            _stop.Cancel();
            _outgoing.Complete();
            _incoming.Complete();
            Interlocked.Exchange(ref _failure, (int)(_serverError == 0 ? failure : _serverError));
        }
    }

    private async Task SendAsync(WebSocket socket)
    {
        var buffer = new byte[RelayPacket.MaxSize];

        while (await _outgoing.WaitAsync(_stop.Token))
        {
            while (_outgoing.TryRead(out var packet))
                await packet.SendAsync(socket, buffer, _stop.Token);
        }
    }

    private async Task ReceiveAsync(WebSocket socket)
    {
        var buffer = new byte[RelayPacket.MaxSize];
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);

        while (true)
        {
            idle.CancelAfter(TimeSpan.FromSeconds(12));
            if (await RelayPacket.ReadAsync(socket, buffer, idle.Token) is not { } packet)
                return;

            switch (packet.Kind)
            {
                case RelayKind.Welcome:
                    if (packet.Peer <= 0 || Encoding.ASCII.GetString(packet.Data.Span) != Room.Code)
                        throw new InvalidDataException();
                    if (packet.Peer > 1)
                        Track(1);
                    break;

                case RelayKind.Joined:
                    Track(packet.Peer);
                    break;

                case RelayKind.Left:
                    _links.TryRemove(packet.Peer, out _);
                    break;

                case RelayKind.Ping when packet.Data.Length == sizeof(long):
                    Queue(packet with { Kind = RelayKind.Pong });
                    continue;

                case RelayKind.Pong when packet.Data.Length == sizeof(long):
                    Measure(packet);
                    continue;

                case RelayKind.Error:
                    _serverError = (RelayError)packet.Peer;
                    return;

                case RelayKind.Game or RelayKind.Replay:
                    break;

                default:
                    throw new InvalidDataException();
            }

            if (!_incoming.TryWrite(packet))
                return;
        }
    }

    private void Track(int peer)
    {
        if (peer <= 0 || _links.Count >= 3 || !_links.TryAdd(peer, (-1, 0)))
            throw new InvalidDataException();

        Ping(peer);
    }

    private async Task HeartbeatAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

        while (await timer.WaitForNextTickAsync(_stop.Token))
        {
            Ping(0); // Keep the host alive even when it is alone in the lobby.

            foreach (var link in _links)
                Ping(link.Key);
        }
    }

    private void Ping(int peer)
    {
        var data = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(data, Environment.TickCount64);
        Queue(new RelayPacket(RelayKind.Ping, peer, data));
    }

    private void Measure(RelayPacket pong)
    {
        if (!_links.TryGetValue(pong.Peer, out var previous))
            return;

        long sample = Environment.TickCount64 - BinaryPrimitives.ReadInt64LittleEndian(pong.Data.Span);
        if (sample is < 0 or > 12000)
            return;

        _links[pong.Peer] = previous.Rtt < 0 ? (sample, 0) :
            (previous.Rtt * 0.875 + sample * 0.125, previous.Jitter * 0.75 + Math.Abs(sample - previous.Rtt) * 0.25);
    }
}
