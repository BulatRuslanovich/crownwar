using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Warcrown.Online;

namespace Warcrown.Relay.Tests;

public sealed class RelayTests
{
    private WebApplication? _app;
    private Uri _server = null!;
    private readonly List<RelayClient> _clients = new();

    [OneTimeSetUp]
    public async Task Start()
    {
        if (Environment.GetEnvironmentVariable("WARCROWN_TEST_RELAY") is { Length: > 0 } address)
        {
            _server = RoomAddress.ParseServer(address) ?? throw new ArgumentException("Invalid WARCROWN_TEST_RELAY");
            return;
        }

        _app = RelayApplication.Build(["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"]);
        await _app.StartAsync();
        _server = RoomAddress.ParseServer(_app.Urls.Single())!;
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_app != null)
            await _app.DisposeAsync();
    }

    [TearDown]
    public async Task CloseClients()
    {
        foreach (var client in _clients)
            client.Dispose();

        await Task.WhenAll(_clients.Select(c => c.Completion)).WaitAsync(TimeSpan.FromSeconds(5));
        _clients.Clear();
    }

    [Test]
    public async Task RelaysToTheRequestedPlayerAndReportsRealPeerIds()
    {
        var host = Host();
        await Expect(host, RelayKind.Welcome, 1);
        var first = await Join(host, 2);
        var second = await Join(host, 3);

        first.Send(1, [21]);
        await Expect(host, RelayKind.Game, 2, [21]);
        second.Send(1, [31]);
        await Expect(host, RelayKind.Game, 3, [31]);
        host.Send(3, [13]);
        host.Send(2, [12]);
        await Expect(first, RelayKind.Game, 1, [12]);
        await Expect(second, RelayKind.Game, 1, [13]);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (host.LinkTo(2) == null || second.LinkTo(1) == null)
            await Task.Delay(10, timeout.Token);
    }

    [Test]
    public async Task RoomsWithIdenticalPeerNumbersAreIsolated()
    {
        var north = Host();
        var south = Host();
        await Expect(north, RelayKind.Welcome, 1);
        await Expect(south, RelayKind.Welcome, 1);
        var first = await Join(north, 2);
        var second = await Join(south, 2);

        first.Send(1, [1]);
        second.Send(1, [2]);
        await Expect(north, RelayKind.Game, 2, [1]);
        await Expect(south, RelayKind.Game, 2, [2]);

        north.Dispose();
        await Expect(first, RelayKind.Error, (int)RelayError.HostLeft);
        south.Send(2, [3]);
        await Expect(second, RelayKind.Game, 1, [3]);
    }

    [Test]
    public async Task AGuestCannotSendTheHostAReplay()
    {
        var host = Host();
        await Expect(host, RelayKind.Welcome, 1);
        var guest = await Join(host, 2);
        guest.SendHistory(1, [new byte[] { 1, 2 }]);

        await Expect(guest, RelayKind.Error, (int)RelayError.Invalid);
        await Expect(host, RelayKind.Left, 2);
    }

    [Test]
    public async Task GuestsCannotAddressOtherGuestsOrSpoofTheHost()
    {
        var host = Host();
        await Expect(host, RelayKind.Welcome, 1);
        var first = await Join(host, 2);
        var second = await Join(host, 3);

        first.Send(3, [123]);
        await Expect(first, RelayKind.Error, (int)RelayError.Invalid);
        await Expect(host, RelayKind.Left, 2);
        host.Send(3, [90]);
        await Expect(second, RelayKind.Game, 1, [90]);
    }

    [Test]
    public async Task FullRoomReleasesSeatsWithoutReusingOldIds()
    {
        var host = Host();
        await Expect(host, RelayKind.Welcome, 1);
        var guest = await Join(host, 2);
        await Join(host, 3);
        await Join(host, 4);
        await Expect(Add(RelayClient.Join(host.Room)), RelayKind.Error, (int)RelayError.Full);

        guest.Dispose();
        await Expect(host, RelayKind.Left, 2);
        await Join(host, 5);
    }

    [Test]
    public async Task ClosingTheHostEvictsGuestsAndAllowsTheSameSaveToReopen()
    {
        var key = RandomNumberGenerator.GetBytes(RoomAddress.KeySize);
        var host = Host(key);
        await Expect(host, RelayKind.Welcome, 1);
        var guest = await Join(host, 2);
        await Expect(Host(key), RelayKind.Error, (int)RelayError.InUse);

        host.Dispose();
        await Expect(guest, RelayKind.Error, (int)RelayError.HostLeft);
        await Expect(Add(RelayClient.Join(host.Room)), RelayKind.Error, (int)RelayError.Missing);

        var reopened = Host(key);
        await Expect(reopened, RelayKind.Welcome, 1);
        Assert.That(reopened.Room, Is.EqualTo(host.Room));
        await Join(reopened, 2);
    }

    [Test]
    public async Task KickDeliversTheReasonBeforeClosing()
    {
        var host = Host();
        await Expect(host, RelayKind.Welcome, 1);
        var guest = await Join(host, 2);
        host.Send(2, [7, 4, 4]);
        host.Kick(2);

        await Expect(guest, RelayKind.Game, 1, [7, 4, 4]);
        await Expect(host, RelayKind.Left, 2);
        await Expect(guest, RelayKind.Error, (int)RelayError.Disconnected);
    }

    [Test]
    public async Task CompleteHistoryArrivesBeforeTheStartBarrier()
    {
        var host = Host();
        await Expect(host, RelayKind.Welcome, 1);
        var guest = await Join(host, 2);
        host.SendHistory(2, Enumerable.Range(0, 36000).Select(BitConverter.GetBytes));
        host.Send(2, [188]);

        int tick = 0;
        while (tick < 36000)
        {
            var packet = await Expect(guest, RelayKind.Replay, 1);
            foreach (var frame in ReplayBatch.Unpack(packet.Data))
            {
                if (BitConverter.ToInt32(frame.Span) != tick++)
                    Assert.Fail("Replay arrived out of order.");
            }
        }

        await Expect(guest, RelayKind.Game, 1, [188]);
    }

    [Test]
    public async Task LocalEndpointChecksHealthAndRejectsBrowserRequests()
    {
        if (_app == null)
            Assert.Ignore("Local HTTP handshake checks only.");

        using var http = new HttpClient { BaseAddress = new Uri(_app.Urls.Single()) };
        Assert.That(await http.GetStringAsync("/healthz"), Is.EqualTo("ok"));
        Assert.That((await http.GetAsync("/ws")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Origin", "https://example.org");
        socket.Options.AddSubProtocol(RelayPacket.Protocol);
        Assert.ThrowsAsync<WebSocketException>(() => socket.ConnectAsync(_server, CancellationToken.None));
    }

    [Test]
    public async Task FragmentedHandshakeIsReassembledAndMalformedFramesAreRejected()
    {
        if (_app == null)
            Assert.Ignore("Local framing checks only.");

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var socket = new ClientWebSocket();
        socket.Options.AddSubProtocol(RelayPacket.Protocol);
        await socket.ConnectAsync(_server, timeout.Token);
        byte[] header = [(byte)RelayKind.Create, 0, 0, 0, 0];
        await socket.SendAsync(header, WebSocketMessageType.Binary, false, timeout.Token);
        await socket.SendAsync(new byte[32], WebSocketMessageType.Binary, true, timeout.Token);
        var buffer = new byte[RelayPacket.MaxSize];
        Assert.That((await RelayPacket.ReadAsync(socket, buffer, timeout.Token))?.Kind, Is.EqualTo(RelayKind.Welcome));
        await socket.SendAsync(new byte[2], WebSocketMessageType.Binary, true, timeout.Token);
        var error = await RelayPacket.ReadAsync(socket, buffer, timeout.Token);
        Assert.That(error?.Kind, Is.EqualTo(RelayKind.Error));
        Assert.That(error?.Peer, Is.EqualTo((int)RelayError.Invalid));
    }

    [Test]
    public async Task ParallelJoinsCannotClaimTheSameSeat()
    {
        if (_app == null)
            Assert.Ignore("Local concurrency check only.");

        var host = Host();
        await Expect(host, RelayKind.Welcome, 1);
        var guests = Enumerable.Range(0, 16).Select(_ => Add(RelayClient.Join(host.Room))).ToArray();
        var results = await Task.WhenAll(guests.Select(NextPacket));

        Assert.That(results.Where(p => p.Kind == RelayKind.Welcome).Select(p => p.Peer), Is.EquivalentTo(new[] { 2, 3, 4 }));
        Assert.That(results.Count(p => p.Kind == RelayKind.Error && p.Peer == (int)RelayError.Full), Is.EqualTo(13));
        for (int id = 2; id <= 4; id++)
            await Expect(host, RelayKind.Joined, id);
    }

    [Test]
    public async Task MaximumPacketIsDeliveredIntact()
    {
        if (_app == null)
            Assert.Ignore("Local boundary check only.");

        var host = Host();
        await Expect(host, RelayKind.Welcome, 1);
        var guest = await Join(host, 2);
        var bytes = RandomNumberGenerator.GetBytes(RelayPacket.MaxData);
        guest.Send(1, bytes);
        await Expect(host, RelayKind.Game, 2, bytes);
    }

    private RelayClient Add(RelayClient client)
    {
        _clients.Add(client);
        return client;
    }

    private RelayClient Host(byte[]? key = null) =>
        Add(RelayClient.Host(_server, key ?? RandomNumberGenerator.GetBytes(RoomAddress.KeySize)));

    private async Task<RelayClient> Join(RelayClient host, int id)
    {
        var guest = Add(RelayClient.Join(host.Room));
        await Expect(guest, RelayKind.Welcome, id);
        await Expect(host, RelayKind.Joined, id);
        return guest;
    }

    private static async Task<RelayPacket> NextPacket(RelayClient client)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        RelayPacket packet;
        while (!client.TryReceive(out packet))
            await Task.Delay(5, timeout.Token);

        return packet;
    }

    private static async Task<RelayPacket> Expect(RelayClient client, RelayKind kind, int peer, byte[]? data = null)
    {
        var packet = await NextPacket(client);
        Assert.That(packet.Kind, Is.EqualTo(kind), $"Received {packet.Kind} ({packet.Peer})");
        Assert.That(packet.Peer, Is.EqualTo(peer));
        if (data != null)
            Assert.That(packet.Data.ToArray(), Is.EqualTo(data));

        return packet;
    }
}
