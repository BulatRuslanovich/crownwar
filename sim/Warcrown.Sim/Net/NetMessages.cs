using Warcrown.Sim.Core;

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
