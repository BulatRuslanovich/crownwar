using System.Numerics;
using System.Text;
using Warcrown.Sim.Core;
using Warcrown.Sim.World;

namespace Warcrown.Sim.Net;

/// <summary>Who holds a lobby slot. Slot i becomes faction i when the match starts.</summary>
public enum NetSlotKind : byte
{
    Empty,
    Human,
    Bot,
}

/// <param name="PeerId">Network peer that controls a human slot (0 for bots and empty slots).</param>
/// <param name="Difficulty">Bot difficulty as <see cref="AI.BotDifficulty"/>.</param>
public sealed record NetSlot(NetSlotKind Kind, string Name, byte Difficulty, byte Team, int PeerId,
    byte Color = byte.MaxValue, byte Position = byte.MaxValue, bool Ready = false, bool Reroll = false);

public abstract record NetMessage;

/// <summary>
/// Client → host on connect. Both sides must run the same build and data. <paramref name="RejoinToken"/> is
/// the key the host gave this player when the match started (empty if none): with it a player who dropped
/// out can come back into the running match.
/// </summary>
public sealed record HelloMessage(string Version, string Name, string RejoinToken = "") : NetMessage;

/// <summary>Host → client: connection refused (a translation key for the reason).</summary>
public sealed record RejectMessage(string Reason) : NetMessage;

/// <summary>Host → all: the current lobby and the mode the host picked.</summary>
public sealed record LobbyMessage(IReadOnlyList<NetSlot> Slots, MatchMode Mode = MatchMode.Versus,
    int Seed = 0, MatchOptions Options = default, byte Countdown = 0, int Revision = 0) : NetMessage;

public enum LobbyChoice : byte { Ready, Color, Reroll }
public sealed record LobbyChoiceMessage(LobbyChoice Choice, byte Value, int Revision) : NetMessage;
public sealed record ChatMessage(int Sender, string Text, bool Team) : NetMessage;
public sealed record LinkMessage(int Faction, int Ping, int Jitter, int Delay, int Silence, bool Returning) : NetMessage;

/// <summary>Client → host: move my slot to another team.</summary>
public sealed record SetTeamMessage(byte Team) : NetMessage;

/// <summary>
/// Host → each client: the match starts; <paramref name="YourFaction"/> is the receiver's slot and
/// <paramref name="RejoinToken"/> its key for coming back after a drop. With <paramref name="Rejoin"/> the match
/// is already running: every frame so far follows, to be replayed before playing on.
/// </summary>
public sealed record StartMessage(int Seed, IReadOnlyList<NetSlot> Slots, int YourFaction, string RejoinToken = "", bool Rejoin = false,
    MatchMode Mode = MatchMode.Versus, MatchOptions Options = default) : NetMessage;

/// <summary>A faction a returning player takes back from its bot, starting with <paramref name="FromTick"/>.</summary>
public sealed record FactionReturn(int Faction, int FromTick);

/// <summary>Peer → host: my commands for <paramref name="Tick"/> (sent even when empty).</summary>
public sealed record InputMessage(int Tick, IReadOnlyList<Command> Commands) : NetMessage;

/// <summary>
/// Host → all: everything to apply before simulating <paramref name="Tick"/>: the commands of every
/// player in a fixed order, factions that a bot takes over from this tick on, and factions whose returning
/// player takes them back from the bot at a later tick (announced ahead, so the player can send input in time).
/// </summary>
public sealed record FrameMessage(int Tick, IReadOnlyList<Command> Commands, IReadOnlyList<int> Takeovers, IReadOnlyList<FactionReturn> Returns)
    : NetMessage;

/// <summary>Returning client → host: the replay reached <paramref name="Tick"/>; the faction can be handed back.</summary>
public sealed record CaughtUpMessage(int Tick) : NetMessage;

/// <summary>
/// A player asks to pause or resume the match (client to host; <paramref name="By"/> is ignored), or the host tells
/// everyone that it is now paused or running, and who did it.
/// </summary>
public sealed record PauseMessage(bool Paused, string By = "") : NetMessage;

/// <summary>Peer → host: state fingerprint after simulating <paramref name="Tick"/>.</summary>
public sealed record ChecksumMessage(int Tick, ulong Value) : NetMessage;

/// <summary>Host → all: peers diverged at <paramref name="Tick"/>; the match cannot continue.</summary>
public sealed record DesyncMessage(int Tick) : NetMessage;

/// <summary>
/// Compact binary encoding of all network messages. Decoding treats input as untrusted:
/// sizes are bounded and malformed data throws <see cref="FormatException"/>.
/// The match mode goes last in the lobby and start messages and may be missing (Versus): saves made before the Defense
/// mode still load.
/// </summary>
public static class NetCodec
{
    public const int MaxMessageBytes = 64 * 1024;
    private const int MaxListLength = 1024;
    private const int MaxStringBytes = byte.MaxValue;

    private enum Tag : byte
    {
        Hello = 1, Reject, Lobby, SetTeam, Start, Input, Frame, Checksum, Desync, CaughtUp, Pause, LobbyChoice, Chat, Link,
    }

    private enum CommandTag : byte
    {
        Move = 1, Attack, Recruit, Build, Upgrade, Demolish, Rally, ProposePeace, AnswerPeace, DeclareWar, ChooseDoctrine, Aid,
    }

    public static byte[] Encode(NetMessage message)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Encoding.UTF8);
        switch (message)
        {
            case HelloMessage m: w.Write((byte)Tag.Hello); WriteString(w, m.Version); WriteString(w, m.Name); WriteString(w, m.RejoinToken); break;
            case RejectMessage m: w.Write((byte)Tag.Reject); WriteString(w, m.Reason); break;
            case LobbyMessage m:
                w.Write((byte)Tag.Lobby); WriteSlots(w, m.Slots); w.Write((byte)m.Mode);
                w.Write(m.Seed); w.Write(m.Countdown); w.Write(m.Revision); WriteOptions(w, m.Options, m.Slots);
                break;
            case LobbyChoiceMessage m:
                w.Write((byte)Tag.LobbyChoice); w.Write((byte)m.Choice); w.Write(m.Value); w.Write(m.Revision);
                break;
            case ChatMessage m:
                w.Write((byte)Tag.Chat); w.Write(m.Sender); WriteString(w, m.Text); w.Write(m.Team);
                break;
            case LinkMessage m:
                w.Write((byte)Tag.Link); w.Write(m.Faction); w.Write(m.Ping); w.Write(m.Jitter); w.Write(m.Delay);
                w.Write(m.Silence); w.Write(m.Returning);
                break;
            case SetTeamMessage m: w.Write((byte)Tag.SetTeam); w.Write(m.Team); break;
            case StartMessage m:
                w.Write((byte)Tag.Start); w.Write(m.Seed); WriteSlots(w, m.Slots); w.Write(m.YourFaction);
                WriteString(w, m.RejoinToken); w.Write(m.Rejoin); w.Write((byte)m.Mode);
                if (m.Options != default || m.Slots.Any(s => s.Color != byte.MaxValue || s.Position != byte.MaxValue || s.Ready || s.Reroll))
                    WriteOptions(w, m.Options, m.Slots);
                break;
            case InputMessage m: w.Write((byte)Tag.Input); w.Write(m.Tick); WriteCommands(w, m.Commands); break;
            case FrameMessage m:
                w.Write((byte)Tag.Frame);
                w.Write(m.Tick);
                WriteCommands(w, m.Commands);
                WriteIds(w, m.Takeovers);
                WriteCount(w, m.Returns.Count);
                foreach (var ret in m.Returns)
                {
                    w.Write(ret.Faction);
                    w.Write(ret.FromTick);
                }
                break;
            case CaughtUpMessage m: w.Write((byte)Tag.CaughtUp); w.Write(m.Tick); break;
            case PauseMessage m: w.Write((byte)Tag.Pause); w.Write(m.Paused); WriteString(w, m.By); break;
            case ChecksumMessage m: w.Write((byte)Tag.Checksum); w.Write(m.Tick); w.Write(m.Value); break;
            case DesyncMessage m: w.Write((byte)Tag.Desync); w.Write(m.Tick); break;
            default: throw new NotSupportedException($"Cannot encode {message.GetType().Name}.");
        }
        w.Flush();
        return stream.ToArray();
    }

    public static NetMessage Decode(byte[] data)
    {
        if (data.Length == 0 || data.Length > MaxMessageBytes)
            throw new FormatException("Bad message size.");
        try
        {
            using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
            NetMessage message = (Tag)r.ReadByte() switch
            {
                Tag.Hello => new HelloMessage(ReadString(r), ReadString(r), ReadString(r)),
                Tag.Reject => new RejectMessage(ReadString(r)),
                Tag.Lobby => ReadLobby(r),
                Tag.LobbyChoice => new LobbyChoiceMessage(ReadEnum<LobbyChoice>(r), r.ReadByte(), r.ReadInt32()),
                Tag.Chat => new ChatMessage(r.ReadInt32(), ReadString(r), r.ReadBoolean()),
                Tag.Link => new LinkMessage(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadBoolean()),
                Tag.SetTeam => new SetTeamMessage(r.ReadByte()),
                Tag.Start => ReadStart(r),
                Tag.Input => new InputMessage(r.ReadInt32(), ReadCommands(r)),
                Tag.Frame => new FrameMessage(r.ReadInt32(), ReadCommands(r), ReadInts(r), ReadReturns(r)),
                Tag.CaughtUp => new CaughtUpMessage(r.ReadInt32()),
                Tag.Pause => new PauseMessage(r.ReadBoolean(), ReadString(r)),
                Tag.Checksum => new ChecksumMessage(r.ReadInt32(), r.ReadUInt64()),
                Tag.Desync => new DesyncMessage(r.ReadInt32()),
                var tag => throw new FormatException($"Unknown message tag {(byte)tag}."),
            };
            if (r.BaseStream.Position != data.Length)
                throw new FormatException("Trailing bytes in message.");
            return message;
        }
        catch (EndOfStreamException e)
        {
            throw new FormatException("Truncated message.", e);
        }
    }

    private static void WriteOptions(BinaryWriter w, MatchOptions options, IReadOnlyList<NetSlot> slots)
    {
        w.Write((byte)options.Preset); w.Write(options.HideStarts); w.Write(options.SandboxGold);
        w.Write(options.ExtraCap); w.Write(options.FreeUpkeep);
        foreach (var slot in slots)
        {
            w.Write(slot.Color); w.Write(slot.Position); w.Write(slot.Ready); w.Write(slot.Reroll);
        }
    }

    private static MatchOptions ReadOptions(BinaryReader r, List<NetSlot> slots, MatchMode mode)
    {
        var options = new MatchOptions(ReadEnum<MatchPreset>(r), r.ReadBoolean(), r.ReadInt32(), r.ReadByte(), r.ReadBoolean());
        if (!options.AllowedIn(mode)) throw new FormatException("Invalid match options.");
        for (int i = 0; i < slots.Count; i++)
        {
            byte color = r.ReadByte(), position = r.ReadByte();
            if (color is >= 6 and < 255 || position is >= 4 and < 255) throw new FormatException("Invalid slot.");
            slots[i] = slots[i] with { Color = color, Position = position, Ready = r.ReadBoolean(), Reroll = r.ReadBoolean() };
        }
        // Open seats may keep a preferred colour. Occupied seats either have a complete
        // permutation or use the legacy/random sentinel for every start.
        var players = slots.Where(s => s.Kind != NetSlotKind.Empty).ToArray();
        var colors = players.Where(s => s.Color != byte.MaxValue).Select(s => s.Color).ToArray();
        if (colors.Distinct().Count() != colors.Length ||
            players.Any(s => s.Position != byte.MaxValue) &&
            (players.Any(s => s.Position >= players.Length) || players.Select(s => s.Position).Distinct().Count() != players.Length))
            throw new FormatException("Duplicate colour or invalid start order.");
        return options;
    }

    private static LobbyMessage ReadLobby(BinaryReader r)
    {
        var slots = ReadSlots(r);
        var mode = ReadOptionalMode(r);
        if (r.BaseStream.Position == r.BaseStream.Length) return new LobbyMessage(slots, mode);
        int seed = r.ReadInt32(), countdown = r.ReadByte(), revision = r.ReadInt32();
        if (countdown > 3) throw new FormatException("Invalid countdown.");
        return new LobbyMessage(slots, mode, seed, ReadOptions(r, slots, mode), (byte)countdown, revision);
    }

    private static StartMessage ReadStart(BinaryReader r)
    {
        int seed = r.ReadInt32();
        var slots = ReadSlots(r);
        int faction = r.ReadInt32();
        string token = ReadString(r);
        bool rejoin = r.ReadBoolean();
        var mode = ReadOptionalMode(r);
        var options = r.BaseStream.Position == r.BaseStream.Length ? default : ReadOptions(r, slots, mode);
        if (options.Preset == MatchPreset.Siege &&
            slots.Where(s => s.Kind != NetSlotKind.Empty).Select(s => s.Team).Distinct().Count() != 2)
            throw new FormatException("Siege requires two teams.");
        if (faction < 0 || faction >= slots.Count) throw new FormatException("Invalid player.");
        return new StartMessage(seed, slots, faction, token, rejoin, mode, options);
    }

    private static List<FactionReturn> ReadReturns(BinaryReader r)
    {
        int count = ReadCount(r);
        var list = new List<FactionReturn>(count);
        for (int i = 0; i < count; i++)
            list.Add(new FactionReturn(r.ReadInt32(), r.ReadInt32()));
        return list;
    }

    private static void WriteString(BinaryWriter w, string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        if (bytes.Length > MaxStringBytes)
            throw new ArgumentException("String too long for the network.");
        w.Write((byte)bytes.Length);
        w.Write(bytes);
    }

    private static string ReadString(BinaryReader r)
    {
        int length = r.ReadByte();
        var bytes = r.ReadBytes(length);
        if (bytes.Length != length)
            throw new EndOfStreamException();
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>The length of a list that follows; the same limit as <see cref="ReadCount"/>, so nothing is sent that peers would reject.</summary>
    private static void WriteCount(BinaryWriter w, int count)
    {
        if (count > MaxListLength)
            throw new ArgumentException("List too long for the network.");
        w.Write((ushort)count);
    }

    private static int ReadCount(BinaryReader r)
    {
        int count = r.ReadUInt16();
        if (count > MaxListLength)
            throw new FormatException("List too long.");
        return count;
    }

    private static void WriteSlots(BinaryWriter w, IReadOnlyList<NetSlot> slots)
    {
        WriteCount(w, slots.Count);
        foreach (var s in slots)
        {
            w.Write((byte)s.Kind);
            WriteString(w, s.Name);
            w.Write(s.Difficulty);
            w.Write(s.Team);
            w.Write(s.PeerId);
        }
    }

    private static List<NetSlot> ReadSlots(BinaryReader r)
    {
        int count = ReadCount(r);
        if (count is < 1 or > 4) throw new FormatException("Invalid lobby size.");
        var slots = new List<NetSlot>(count);
        for (int i = 0; i < count; i++)
        {
            var kind = (NetSlotKind)r.ReadByte();
            if (!Enum.IsDefined(kind))
                throw new FormatException("Bad slot kind.");
            slots.Add(new NetSlot(kind, ReadString(r), r.ReadByte(), r.ReadByte(), r.ReadInt32()));
        }
        return slots;
    }

    private static List<int> ReadInts(BinaryReader r)
    {
        int count = ReadCount(r);
        var list = new List<int>(count);
        for (int i = 0; i < count; i++)
            list.Add(r.ReadInt32());
        return list;
    }

    private static void WriteIds(BinaryWriter w, IReadOnlyList<int> ids)
    {
        WriteCount(w, ids.Count);
        foreach (int id in ids)
            w.Write(id);
    }

    private static void WriteCommands(BinaryWriter w, IReadOnlyList<Command> commands)
    {
        WriteCount(w, commands.Count);
        foreach (var command in commands)
        {
            switch (command)
            {
                case AidCommand c:
                    w.Write((byte)CommandTag.Aid); w.Write(c.FactionId); w.Write(c.AllyId); w.Write((byte)c.Kind);
                    w.Write(c.Amount); WriteIds(w, c.UnitIds);
                    break;
                case MoveCommand c:
                    w.Write((byte)CommandTag.Move); w.Write(c.FactionId); WriteIds(w, c.UnitIds);
                    w.Write(c.Target.X); w.Write(c.Target.Y); w.Write((byte)c.Mode);
                    break;
                case AttackCommand c:
                    w.Write((byte)CommandTag.Attack); w.Write(c.FactionId); WriteIds(w, c.UnitIds); w.Write(c.TargetId);
                    break;
                case RecruitCommand c:
                    w.Write((byte)CommandTag.Recruit); w.Write(c.FactionId); w.Write(c.BuildingId); WriteString(w, c.UnitTypeId);
                    break;
                case BuildCommand c:
                    w.Write((byte)CommandTag.Build); w.Write(c.FactionId); WriteString(w, c.BuildingTypeId);
                    w.Write(c.Anchor.X); w.Write(c.Anchor.Y);
                    break;
                case UpgradeCommand c:
                    w.Write((byte)CommandTag.Upgrade); w.Write(c.FactionId); w.Write(c.BuildingId);
                    break;
                case DemolishCommand c:
                    w.Write((byte)CommandTag.Demolish); w.Write(c.FactionId); w.Write(c.BuildingId);
                    break;
                case ProposePeaceCommand c:
                    w.Write((byte)CommandTag.ProposePeace); w.Write(c.FactionId); w.Write(c.OtherFactionId);
                    break;
                case AnswerPeaceCommand c:
                    w.Write((byte)CommandTag.AnswerPeace); w.Write(c.FactionId); w.Write(c.OtherFactionId); w.Write(c.Accept);
                    break;
                case DeclareWarCommand c:
                    w.Write((byte)CommandTag.DeclareWar); w.Write(c.FactionId); w.Write(c.OtherFactionId);
                    break;
                case ChooseDoctrineCommand c:
                    w.Write((byte)CommandTag.ChooseDoctrine); w.Write(c.FactionId); WriteString(w, c.DoctrineId);
                    break;
                case SetRallyCommand c:
                    w.Write((byte)CommandTag.Rally); w.Write(c.FactionId); w.Write(c.BuildingId);
                    w.Write(c.Point.HasValue);
                    if (c.Point is { } point) { w.Write(point.X); w.Write(point.Y); }
                    break;
                default:
                    throw new NotSupportedException($"Cannot encode {command.GetType().Name}.");
            }
        }
    }

    private static List<Command> ReadCommands(BinaryReader r)
    {
        int count = ReadCount(r);
        var commands = new List<Command>(count);
        for (int i = 0; i < count; i++)
        {
            commands.Add((CommandTag)r.ReadByte() switch
            {
                CommandTag.Aid => new AidCommand(r.ReadInt32(), r.ReadInt32(), ReadEnum<AidKind>(r), r.ReadInt32(), ReadInts(r)),
                CommandTag.Move => new MoveCommand(r.ReadInt32(), ReadInts(r), ReadVector(r), ReadMode(r)),
                CommandTag.Attack => new AttackCommand(r.ReadInt32(), ReadInts(r), r.ReadInt32()),
                CommandTag.Recruit => new RecruitCommand(r.ReadInt32(), r.ReadInt32(), ReadString(r)),
                CommandTag.Build => new BuildCommand(r.ReadInt32(), ReadString(r), new Cell(r.ReadInt32(), r.ReadInt32())),
                CommandTag.Upgrade => new UpgradeCommand(r.ReadInt32(), r.ReadInt32()),
                CommandTag.Demolish => new DemolishCommand(r.ReadInt32(), r.ReadInt32()),
                CommandTag.Rally => new SetRallyCommand(r.ReadInt32(), r.ReadInt32(), r.ReadBoolean() ? ReadVector(r) : null),
                CommandTag.ProposePeace => new ProposePeaceCommand(r.ReadInt32(), r.ReadInt32()),
                CommandTag.AnswerPeace => new AnswerPeaceCommand(r.ReadInt32(), r.ReadInt32(), r.ReadBoolean()),
                CommandTag.DeclareWar => new DeclareWarCommand(r.ReadInt32(), r.ReadInt32()),
                CommandTag.ChooseDoctrine => new ChooseDoctrineCommand(r.ReadInt32(), ReadString(r)),
                var tag => throw new FormatException($"Unknown command tag {(byte)tag}."),
            });
        }
        return commands;
    }

    private static T ReadEnum<T>(BinaryReader r) where T : struct, Enum
    {
        var value = (T)Enum.ToObject(typeof(T), r.ReadByte());
        return Enum.IsDefined(value) ? value : throw new FormatException($"Invalid {typeof(T).Name}.");
    }

    private static Vector2 ReadVector(BinaryReader r)
    {
        var v = new Vector2(r.ReadSingle(), r.ReadSingle());
        if (!float.IsFinite(v.X) || !float.IsFinite(v.Y))
            throw new FormatException("Non-finite position.");
        return v;
    }

    private static MatchMode ReadOptionalMode(BinaryReader r)
    {
        if (r.BaseStream.Position == r.BaseStream.Length)
            return MatchMode.Versus;
        var mode = (MatchMode)r.ReadByte();
        return Enum.IsDefined(mode) ? mode : throw new FormatException("Bad match mode.");
    }

    private static MoveMode ReadMode(BinaryReader r)
    {
        var mode = (MoveMode)r.ReadByte();
        return Enum.IsDefined(mode) ? mode : throw new FormatException("Bad move mode.");
    }
}
