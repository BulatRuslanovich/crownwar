using Warcrown.Online;

namespace Warcrown.Relay.Tests;

public sealed class ProtocolTests
{
    [TestCase("rooms.example", "wss://rooms.example/ws")]
    [TestCase("https://ROOMS.example:443/", "wss://rooms.example/ws")]
    [TestCase("wss://other.example:8043/game", "wss://other.example:8043/game")]
    [TestCase("http://127.0.0.1:5080", "ws://127.0.0.1:5080/ws")]
    [TestCase("ws://[::1]:5080/ws", "ws://[::1]:5080/ws")]
    public void NormalizesEndpoint(string input, string expected)
    {
        Assert.That(RoomAddress.ParseServer(input)?.AbsoluteUri, Is.EqualTo(expected));
    }

    [TestCase("")]
    [TestCase("http://rooms.example")]
    [TestCase("ws://example.net:5080")]
    [TestCase("wss://member:pass@rooms.example/ws")]
    [TestCase("wss://host/ws#CODE")]
    [TestCase("wss://host/ws?token=secret")]
    [TestCase("wss://example .net")]
    [TestCase("ftp://other.example")]
    [TestCase("wss://")]
    public void RejectsInvalidEndpoint(string input)
    {
        Assert.That(RoomAddress.ParseServer(input), Is.Null);
    }

    [Test]
    public void LocalOverridesArePortableAndAnEnvironmentVariableWins()
    {
        var folder = Directory.CreateTempSubdirectory("warcrown-config-");
        string path = Path.Combine(folder.FullName, RelaySettings.FileName);

        try
        {
            Assert.That(RelaySettings.ReadOverride(folder.FullName, null), Is.Null);

            File.WriteAllText(path, "wss://play.example.org/ws\r\n");
            Assert.That(RelaySettings.ReadOverride(folder.FullName, ""), Is.EqualTo("wss://play.example.org/ws"));
            Assert.That(RelaySettings.ReadOverride(folder.FullName, " other.example.org "), Is.EqualTo("other.example.org"));

            File.WriteAllText(path, new string('a', 513));
            Assert.That(RelaySettings.ReadOverride(folder.FullName, null), Is.Empty);
        }
        finally
        {
            File.Delete(path);
            folder.Delete();
        }
    }

    [TestCase("ws://127.0.0.1:5080/ws")]
    [TestCase("wss://localhost/ws")]
    [TestCase("http://play.example.org/ws")]
    [TestCase("wss://play.example.org/ws#ABCDE-FGHJK")]
    [TestCase("example.org\nother.example.org")]
    [TestCase("<html>File unavailable</html>")]
    public void RemoteConfigurationCanOnlySelectOnePublicSecureEndpoint(string text)
    {
        Assert.That(RelaySettings.ParseRelease(text), Is.Null);
    }

    [Test]
    public async Task RemoteLookupRejectsInsecureSourcesBeforeConnecting()
    {
        var endpoint = await RelaySettings.FromReleaseAsync("http://localhost/server.txt", CancellationToken.None);
        Assert.That(endpoint, Is.Null);
        Assert.That(RelaySettings.ParseRelease("wss://play.example.org/ws\r\n")?.AbsoluteUri, Is.EqualTo("wss://play.example.org/ws"));
    }

    [Test]
    public void InvitationIsPortableAndSeparateFromTheHostKey()
    {
        var key = Enumerable.Range(0, RoomAddress.KeySize).Select(i => (byte)i).ToArray();
        var server = RoomAddress.ParseServer("example.org")!;
        var room = RoomAddress.FromKey(server, key);
        var saved = RoomAddress.ForSave(server, key);

        Assert.That(room.Invitation, Does.Not.Contain(Convert.ToHexString(key)));
        Assert.That(room.DisplayCode, Does.Match("^[A-HJ-NP-Z2-9]{5}-[A-HJ-NP-Z2-9]{5}$"));
        Assert.That(RoomAddress.Parse("", room.Invitation.ToLowerInvariant()), Is.EqualTo(room));
        Assert.That(RoomAddress.Parse("example.org", " " + room.DisplayCode.Replace("-", " ")), Is.EqualTo(room));
        Assert.That(RoomAddress.Parse("example.org", "ABCDE-00000"), Is.Null);
        Assert.That(RoomAddress.Parse("example.org", "ABCDE#FGHJK"), Is.Null);
        Assert.That(RoomAddress.SavedKey(server, saved), Is.EqualTo(key));
        Assert.That(RoomAddress.SavedKey(new Uri("wss://another.example/ws"), saved), Is.Null);
        Assert.That(RoomAddress.SavedKey(server, saved[..^1] + "!"), Is.Null);
    }

    [Test]
    public void LargeReplayPreservesFrameOrderAndSize()
    {
        var frames = Enumerable.Range(0, 36000).Select(BitConverter.GetBytes)
            .Append(new byte[RelayPacket.MaxData]).Append(new byte[] { 1 }).ToList();
        var packets = ReplayBatch.Pack(4, frames).ToList();
        var result = packets.SelectMany(p => p.Kind == RelayKind.Replay ? ReplayBatch.Unpack(p.Data) : [p.Data]);

        Assert.That(packets, Has.Count.LessThan(10));
        Assert.That(packets.All(p => p.Peer == 4 && p.Data.Length <= RelayPacket.MaxData), Is.True);
        Assert.That(result.Select(m => m.ToArray()).ToArray(), Is.EqualTo(frames));
    }

    [Test]
    public void InvalidReplayCannotLoopOrOverrunThePacket()
    {
        foreach (byte[] malformed in new byte[][] { [], [1], [0, 0, 0, 0], [8, 0, 0, 0, 1], [255, 255, 255, 255] })
            Assert.Throws<InvalidDataException>(() => ReplayBatch.Unpack(malformed).ToArray());
    }

    [Test]
    public void IndependentQueuesCannotExhaustTheGlobalBudget()
    {
        var budget = new QueueBudget(10);
        var first = new PacketQueue(10, shared: budget);
        var second = new PacketQueue(10, shared: budget);
        var data = new RelayPacket(RelayKind.Game, 1, new byte[8]);

        Assert.That(first.TryWrite(data), Is.True);
        Assert.That(second.TryWrite(data), Is.False);
        Assert.That(first.TryRead(out _), Is.True);
        first.Complete();
        Assert.That(first.TryWrite(data), Is.False);
        Assert.That(second.TryWrite(data), Is.True);
    }

    [Test]
    public void QueueLimitsBothPacketCountAndBytesAndReturnsCapacity()
    {
        var queue = new PacketQueue(10, 2);
        var packet = new RelayPacket(RelayKind.Game, 1, new byte[7]);
        Assert.That(queue.TryWrite(packet), Is.True);
        Assert.That(queue.TryWrite(packet), Is.False);
        Assert.That(queue.TryWrite(new RelayPacket(RelayKind.Kick, 2)), Is.True);
        Assert.That(queue.TryWrite(new RelayPacket(RelayKind.Kick, 3)), Is.False);
        Assert.That(queue.TryRead(out _), Is.True);
        Assert.That(queue.TryWrite(packet), Is.True);
    }
}
