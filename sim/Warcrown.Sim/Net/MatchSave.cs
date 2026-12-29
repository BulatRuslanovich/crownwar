using System.Text;

namespace Warcrown.Sim.Net;

/// <summary>A human player of a saved match: their faction, rejoin key and name.</summary>
public sealed record SavedPlayer(int Faction, string Token, string Name);

/// <summary>Everything a host needs to resume a network match.</summary>
public sealed record SavedMatch(
    string Version,
    StartMessage Start,
    IReadOnlyList<SavedPlayer> Players,
    IReadOnlyList<FrameMessage> Frames);

/// <summary>
/// A header followed by length-prefixed frames. A crash may leave an incomplete final record.
/// Merely opening the network menu must never change the save.
/// </summary>
public static class MatchSave
{
    private const uint Magic = 0x5641534C; // "LSAV"

    public static void WriteHeader(Stream stream, string version, StartMessage start, IEnumerable<SavedPlayer> players)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(version);
        WriteRecord(writer, NetCodec.Encode(start));

        var roster = players.ToList();
        writer.Write(roster.Count);

        foreach (var player in roster)
        {
            writer.Write(player.Faction);
            writer.Write(player.Token);
            writer.Write(player.Name);
        }
    }

    public static void AppendFrames(Stream stream, IEnumerable<FrameMessage> frames)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        foreach (var frame in frames)
            WriteRecord(writer, NetCodec.Encode(frame));
    }

    /// <summary>Reads all consecutive frames. A broken header makes the whole save unusable.</summary>
    public static SavedMatch? Read(Stream stream) => Read(stream, out _);

    /// <summary>
    /// Recheck the file under the writer's lock in case it changed since the menu opened.
    /// New frames must follow the last good record, or the next load will stop at the old damage.
    /// </summary>
    public static bool PrepareAppend(Stream stream, SavedMatch expected)
    {
        stream.Position = 0;
        var current = Read(stream, out long validLength);

        if (current == null || current.Version != expected.Version
            || current.Frames.Count != expected.Frames.Count
            || !current.Players.SequenceEqual(expected.Players)
            || !NetCodec.Encode(current.Start).SequenceEqual(NetCodec.Encode(expected.Start)))
            return false;

        if (validLength < stream.Length)
            stream.SetLength(validLength);

        stream.Position = validLength;

        return true;
    }

    private static SavedMatch? Read(Stream stream, out long validLength)
    {
        validLength = 0;

        try
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);

            if (reader.ReadUInt32() != Magic)
                return null;

            string version = reader.ReadString();
            if (ReadMessage(reader) is not StartMessage start)
                return null;

            int count = reader.ReadInt32();
            if (count != start.Slots.Count(slot => slot.Kind == NetSlotKind.Human))
                return null;

            var players = new List<SavedPlayer>(count);

            for (int i = 0; i < count; i++)
            {
                int faction = reader.ReadInt32();

                if (faction < 0 || faction >= start.Slots.Count || start.Slots[faction].Kind != NetSlotKind.Human
                    || players.Any(player => player.Faction == faction))
                    return null;

                players.Add(new SavedPlayer(faction, reader.ReadString(), reader.ReadString()));
            }

            var frames = new List<FrameMessage>();

            while (true)
            {
                if (stream.CanSeek)
                    validLength = stream.Position;

                if (ReadMessage(reader) is not FrameMessage frame || frame.Tick != frames.Count + 1)
                    break;

                frames.Add(frame);
            }

            return new SavedMatch(version, start, players, frames);
        }
        catch (Exception e) when (e is FormatException or IOException)
        {
            return null;
        }
    }

    private static void WriteRecord(BinaryWriter writer, byte[] data)
    {
        writer.Write(data.Length);
        writer.Write(data);
    }

    private static NetMessage? ReadMessage(BinaryReader reader)
    {
        try
        {
            int length = reader.ReadInt32();
            if (length <= 0 || length > NetCodec.MaxMessageBytes)
                return null;

            var data = reader.ReadBytes(length);

            return data.Length == length ? NetCodec.Decode(data) : null;
        }
        catch (Exception e) when (e is EndOfStreamException or FormatException)
        {
            return null;
        }
    }
}
