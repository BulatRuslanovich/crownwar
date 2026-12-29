using Warcrown.Sim.Core;

namespace Warcrown.Sim.Net;

/// <summary>
/// Host side of host-relayed lockstep. Every human faction sends one <see cref="InputMessage"/> per tick
/// (possibly empty) for tick T + <see cref="InputDelay"/>. Once the inputs of all humans still in the game
/// have arrived for a tick, the host emits a <see cref="FrameMessage"/> for it; every peer (the host included)
/// applies frames in order, so all simulations receive exactly the same commands on the same tick.
/// </summary>
public sealed class LockstepHost
{
    /// <summary>Initial delay and number of bootstrap frames (150 ms at 20 ticks/s).</summary>
    public const int InputDelay = 3;

    /// <summary>Inputs this far ahead of the next frame are refused (a misbehaving or broken peer).</summary>
    private const int MaxTicksAhead = 200;

    private readonly SortedSet<int> _humans;
    private readonly Dictionary<int, Dictionary<int, IReadOnlyList<Command>>> _inputs = new();
    private readonly List<int> _pendingTakeovers = new();
    private readonly List<FactionReturn> _pendingReturns = new();

    /// <summary>Returning factions: their input is needed only from this tick on (the bot plays until then).</summary>
    private readonly Dictionary<int, int> _returnAt = new();
    private int _nextFrameTick;

    /// <summary>
    /// Ticks up to here need no input: nobody could have sent any yet (the first ticks of a match, or of a match
    /// resumed from a save, since inputs are always addressed <see cref="InputDelay"/> ticks ahead).
    /// </summary>
    private readonly int _freeUntil;

    /// <param name="nextFrameTick">The first tick to make a frame for: 1 for a new match, the tick after the last
    /// saved frame for a match resumed from a save.</param>
    public LockstepHost(IEnumerable<int> humanFactions, int nextFrameTick = 1)
    {
        _humans = new SortedSet<int>(humanFactions);
        _nextFrameTick = nextFrameTick;
        _freeUntil = nextFrameTick + InputDelay - 1;
    }

    /// <summary>Human factions the host is still waiting on.</summary>
    public IReadOnlyCollection<int> Humans => _humans;

    public int NextFrameTick => _nextFrameTick;

    /// <summary>Is this particular human holding up the next frame? Ignore initial ticks and bot control during rejoin.</summary>
    public bool NeedsInput(int faction) => _nextFrameTick > _freeUntil && _humans.Contains(faction)
        && (!_returnAt.TryGetValue(faction, out int from) || _nextFrameTick >= from)
        && (!_inputs.TryGetValue(_nextFrameTick, out var input) || !input.ContainsKey(faction));

    /// <summary>
    /// Records a faction's commands for a tick. Each command is re-stamped with the sender's faction:
    /// a peer cannot order someone else's units, whatever it puts in the message.
    /// </summary>
    public void SubmitInput(int faction, InputMessage input)
    {
        if (!_humans.Contains(faction) || input.Tick < _nextFrameTick || input.Tick > _nextFrameTick + MaxTicksAhead)
            return;
        if (_returnAt.TryGetValue(faction, out int from) && input.Tick < from)
            return; // still the bot's turn

        if (!_inputs.TryGetValue(input.Tick, out var byFaction))
            _inputs[input.Tick] = byFaction = new Dictionary<int, IReadOnlyList<Command>>();

        byFaction.TryAdd(faction, input.Commands.Select(c => c with { FactionId = faction }).ToList());
    }

    /// <summary>The faction's player left: stop waiting for it and hand it to a bot in the next frame.</summary>
    public void DropFaction(int faction)
    {
        if (_humans.Remove(faction))
            _pendingTakeovers.Add(faction);
    }

    /// <summary>
    /// A player who dropped out is back and has caught up: they take the faction back from the bot at
    /// <paramref name="fromTick"/> (announced in the next frame). Their input is awaited from then on.
    /// </summary>
    public void RestoreFaction(int faction, int fromTick)
    {
        if (_humans.Contains(faction))
            return;

        fromTick = Math.Max(fromTick, _nextFrameTick + 1);
        _humans.Add(faction);
        _returnAt[faction] = fromTick;
        _pendingReturns.Add(new FactionReturn(faction, fromTick));
    }

    /// <summary>Frames that are complete, in tick order. Ticks before the first possible input are always ready.</summary>
    public List<FrameMessage> CollectReadyFrames()
    {
        var frames = new List<FrameMessage>();

        while (true)
        {
            int tick = _nextFrameTick;
            _inputs.TryGetValue(tick, out var byFaction);

            bool ready = tick <= _freeUntil || _humans.All(f =>
                (_returnAt.TryGetValue(f, out int from) && tick < from) || (byFaction != null && byFaction.ContainsKey(f)));
            if (!ready)
                break;

            // Fixed order: by faction, then in the order the player issued them.
            var commands = new List<Command>();

            if (byFaction != null)
            {
                foreach (int faction in byFaction.Keys.Order())
                    commands.AddRange(byFaction[faction]);
            }

            frames.Add(new FrameMessage(tick, commands, _pendingTakeovers.ToList(), _pendingReturns.ToList()));
            _pendingTakeovers.Clear();
            _pendingReturns.Clear();

            foreach (int done in _returnAt.Where(r => r.Value <= tick).Select(r => r.Key).ToList())
                _returnAt.Remove(done);

            _inputs.Remove(tick);
            _nextFrameTick++;

            if (frames.Count >= MaxTicksAhead)
                break;
        }

        return frames;
    }
}

/// <summary>
/// One player's side of lockstep: buffers frames from the host and batches local commands into the
/// input for the tick they will take effect on.
/// </summary>
public sealed class LockstepPeer
{
    /// <summary>Upper bound for <see cref="InputDelay"/> (half a second): beyond that the game feels broken anyway.</summary>
    public const int MaxInputDelay = 10;
    public const int MinInputDelay = 1;

    // Include both frame polls. A single tick is reserved for fast, stable links.
    public static int TargetDelay(double pingMs, double jitterMs, double frameMs)
    {
        if (pingMs < 0 || jitterMs < 0)
            return LockstepHost.InputDelay;

        double budget = pingMs + 4 * jitterMs + 2 * frameMs + 5;
        return Math.Clamp((int)Math.Ceiling(budget / (Simulation.TickDuration * 1000)), MinInputDelay, MaxInputDelay);
    }

    private readonly Dictionary<int, FrameMessage> _frames = new();
    private readonly List<Command> _local = new();

    /// <summary>The last tick an input was sent for; ticks up to the host's delay need none.</summary>
    private int _lastInputTick = LockstepHost.InputDelay;
    private int _inputDelay = LockstepHost.InputDelay;

    /// <summary>
    /// How many ticks ahead this player's commands are sent. A player far from the host (slow or jittery link)
    /// sends further ahead, so the host has the input before it needs it instead of everyone stalling.
    /// It can change at any time: <see cref="TakeInputs"/> keeps exactly one input per tick.
    /// </summary>
    public int InputDelay
    {
        get => _inputDelay;
        set => _inputDelay = Math.Clamp(value, MinInputDelay, MaxInputDelay);
    }

    public void QueueLocal(Command command) => _local.Add(command);

    public void ReceiveFrame(FrameMessage frame)
    {
        _frames.TryAdd(frame.Tick, frame);
        LatestFrameTick = Math.Max(LatestFrameTick, frame.Tick);
    }

    /// <summary>The newest frame received: how far the match has gone at the host.</summary>
    public int LatestFrameTick { get; private set; }

    public bool HasFrame(int tick) => _frames.ContainsKey(tick);

    public FrameMessage TakeFrame(int tick)
    {
        var frame = _frames[tick];
        _frames.Remove(tick);
        return frame;
    }

    /// <summary>
    /// Called once per simulated tick: the inputs to send, normally one, carrying all commands queued since the
    /// last call for the tick <see cref="InputDelay"/> ahead. After the delay grew, the skipped ticks get empty
    /// inputs (the host waits for every tick); after it shrank, nothing is sent until the ticks catch up with
    /// the last input (the commands wait for the next one), so no tick ever gets two.
    /// </summary>
    public List<InputMessage> TakeInputs(int currentTick)
    {
        var inputs = new List<InputMessage>();
        int target = currentTick + _inputDelay;
        if (target <= _lastInputTick)
            return inputs;

        while (_lastInputTick < target - 1)
            inputs.Add(new InputMessage(++_lastInputTick, Array.Empty<Command>()));

        inputs.Add(new InputMessage(++_lastInputTick, _local.ToList()));
        _local.Clear();

        return inputs;
    }
}

/// <summary>Host-side comparison of state checksums reported by peers.</summary>
public sealed class ChecksumTracker
{
    /// <summary>
    /// The host's own values, kept for the whole match (one a second): a player who rejoins replays the
    /// match from the start, and those reports are checked against them too.
    /// </summary>
    private readonly Dictionary<int, ulong> _reference = new();
    private readonly Dictionary<int, List<ulong>> _pending = new();

    /// <summary>Records the host's own checksum; returns true if an earlier peer report disagrees.</summary>
    public bool RecordOwn(int tick, ulong value)
    {
        _reference[tick] = value;
        return _pending.Remove(tick, out var reports) && reports.Any(r => r != value);
    }

    /// <summary>Records a peer's checksum; returns true if it disagrees with the host's.</summary>
    public bool RecordPeer(int tick, ulong value)
    {
        if (_reference.TryGetValue(tick, out ulong own))
            return own != value;

        if (!_pending.TryGetValue(tick, out var list))
            _pending[tick] = list = new List<ulong>();

        list.Add(value);

        return false;
    }
}
