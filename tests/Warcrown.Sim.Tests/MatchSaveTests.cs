using System.Numerics;
using Warcrown.Sim.Core;
using Warcrown.Sim.Net;

namespace Warcrown.Sim.Tests;

public class MatchSaveTests
{
    private static readonly StartMessage Start = new(77, new[]
    {
        new NetSlot(NetSlotKind.Human, "Аня", 0, 0, 1),
        new NetSlot(NetSlotKind.Human, "Борис", 0, 1, 2),
    }, 0, "tok0");

    private static readonly SavedPlayer[] Players =
    {
        new(0, "tok0", "Аня"),
        new(1, "tok1", "Борис"),
    };

    private static FrameMessage Frame(int tick) => new(tick, [], [], []);

    private static MemoryStream CreateSave()
    {
        var stream = new MemoryStream();
        MatchSave.WriteHeader(stream, "1.0+x", Start, Players);
        MatchSave.AppendFrames(stream, [Frame(1), Frame(2)]);

        return stream;
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(5)]
    [TestCase(12)]
    public void ResumedFramesSurviveASecondLoadAfterAnInterruptedWrite(int bytesWritten)
    {
        using var stream = CreateSave();
        long complete = stream.Length;
        MatchSave.AppendFrames(stream, [Frame(3)]);
        stream.SetLength(complete + bytesWritten);
        stream.Position = 0;

        var save = MatchSave.Read(stream)!;
        Assert.That(save.Frames, Has.Count.EqualTo(2));
        Assert.That(stream.Length, Is.EqualTo(complete + bytesWritten), "Browsing saves is read-only.");

        Assert.That(MatchSave.PrepareAppend(stream, save), Is.True);
        Assert.That(stream.Position, Is.EqualTo(complete));
        MatchSave.AppendFrames(stream, [Frame(3), Frame(4)]);

        stream.Position = 0;

        var restored = MatchSave.Read(stream)!;
        Assert.That(restored.Frames.Select(frame => frame.Tick), Is.EqualTo(new[] { 1, 2, 3, 4 }));
    }

    [Test]
    public void BrokenRecordDoesNotHideEarlierFrames()
    {
        using var stream = CreateSave();
        long complete = stream.Length;
        stream.Write(new byte[] { 1, 0, 0, 0, 255 });
        stream.Position = 0;

        var save = MatchSave.Read(stream)!;
        Assert.That(save.Frames, Has.Count.EqualTo(2));
        Assert.That(MatchSave.PrepareAppend(stream, save), Is.True);
        Assert.That(stream.Length, Is.EqualTo(complete));
    }

    [Test]
    public void ANewerSaveMustNotBeTruncated()
    {
        using var stream = CreateSave();
        stream.Position = 0;

        var old = MatchSave.Read(stream)!;
        MatchSave.AppendFrames(stream, [Frame(3)]);

        var current = stream.ToArray();

        Assert.That(MatchSave.PrepareAppend(stream, old), Is.False);
        Assert.That(stream.ToArray(), Is.EqualTo(current));
    }

    [Test]
    public void ReplacingACommandWithOneOfTheSameSizeBlocksResume()
    {
        static MemoryStream March(int x)
        {
            var stream = CreateSave();
            var move = new MoveCommand(0, [4, 5], new Vector2(x, 15));
            MatchSave.AppendFrames(stream, [new FrameMessage(3, [move], [], [])]);
            stream.Position = 0;
            return stream;
        }

        using var original = March(10);
        var saved = MatchSave.Read(original)!;
        Assert.That(MatchSave.PrepareAppend(original, saved), Is.True);

        using var replacement = March(20);
        var before = replacement.ToArray();
        Assert.That(replacement.Length, Is.EqualTo(original.Length));
        Assert.That(MatchSave.PrepareAppend(replacement, saved), Is.False);
        Assert.That(replacement.ToArray(), Is.EqualTo(before));
    }

    [Test]
    public void ReplacingAnEmptyFrameWithATakeoverBlocksResume()
    {
        using var original = CreateSave();
        original.Position = 0;
        var saved = MatchSave.Read(original)!;

        using var replacement = new MemoryStream();
        MatchSave.WriteHeader(replacement, saved.Version, Start, Players);
        MatchSave.AppendFrames(replacement, [Frame(1), new FrameMessage(2, [], [1], [])]);

        Assert.That(MatchSave.PrepareAppend(replacement, saved), Is.False);
    }

    [Test]
    public void HostMustOccupyAHumanSeat()
    {
        using var stream = new MemoryStream();
        var slots = new[] { Start.Slots[0] with { Kind = NetSlotKind.Bot }, Start.Slots[1] };
        MatchSave.WriteHeader(stream, "1.0+x", Start with { Slots = slots }, [Players[1]]);
        stream.Position = 0;

        Assert.That(MatchSave.Read(stream), Is.Null);
    }

    [Test]
    public void EveryTruncatedHeaderIsRejectedWithoutThrowing()
    {
        using var stream = new MemoryStream();
        MatchSave.WriteHeader(stream, "1.0+x", Start, Players);
        var bytes = stream.ToArray();

        for (int length = 0; length < bytes.Length; length++)
        {
            using var cut = new MemoryStream(bytes, 0, length);
            Assert.That(MatchSave.Read(cut), Is.Null, $"Cut after byte {length}");
        }
    }

    [Test]
    public void DuplicateOrMissingHumanSeatsAreRejected()
    {
        using var stream = new MemoryStream();
        MatchSave.WriteHeader(stream, "1.0+x", Start, [Players[0], Players[0]]);
        stream.Position = 0;
        Assert.That(MatchSave.Read(stream), Is.Null);

        using var missing = new MemoryStream();
        MatchSave.WriteHeader(missing, "1.0+x", Start, [Players[0]]);
        missing.Position = 0;
        Assert.That(MatchSave.Read(missing), Is.Null);
    }
}
