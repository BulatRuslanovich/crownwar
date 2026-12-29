using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Warcrown.Sim.AI;
using Warcrown.Sim.Core;
using Warcrown.Sim.Net;

namespace Warcrown.Net;

/// <summary>The host's lobby: slots, teams, newcomers saying hello, and the start of the match.</summary>
public partial class NetSession
{
    /// <summary>
    /// Host: pick the mode. Defense is for people only (the waves are the enemy), so its bot slots are opened again;
    /// teams do not matter there (everyone defends together).
    /// </summary>
    public void SetMode(MatchMode mode)
    {
        if (!IsHost || InMatch || mode == Mode)
            return;

        Mode = mode;

        if (!Options.AllowedIn(mode))
            Options = default;

        if (mode == MatchMode.Defense)
            for (int i = 0; i < Slots.Count; i++)
                if (Slots[i].Kind == NetSlotKind.Bot)
                    Slots[i] = Slots[i] with { Kind = NetSlotKind.Empty };

        LobbyChanged();
    }

    /// <summary>Host: turn a non-player slot into a bot of the given difficulty (not in Defense), or empty it.</summary>
    public void SetSlot(int index, NetSlotKind kind, BotDifficulty difficulty)
    {
        if (!IsHost || InMatch || index <= 0 || index >= Slots.Count || Slots[index].Kind == NetSlotKind.Human || kind == NetSlotKind.Human
            || (kind == NetSlotKind.Bot && Mode == MatchMode.Defense))
            return;

        if (Slots[index].Kind == kind && (kind == NetSlotKind.Empty || Slots[index].Difficulty == (byte)difficulty))
            return;

        Slots[index] = Slots[index] with
        {
            Kind = kind,
            Difficulty = (byte)difficulty,
            Name = "",
            Color = Slots[index].Kind == NetSlotKind.Empty ? FreeColor(index) : Slots[index].Color
        };
        LobbyChanged();
    }

    /// <summary>Host: move any slot to a team. Clients use <see cref="RequestTeam"/> for their own slot.</summary>
    public void SetTeam(int index, int team)
    {
        if (!IsHost || InMatch || index < 0 || index >= Slots.Count)
            return;
        if (Options.Preset == MatchPreset.Royale || Mode == MatchMode.Defense || Slots[index].Team == team)
            return;

        Slots[index] = Slots[index] with { Team = (byte)Math.Clamp(team, 0, MaxSlots - 1) };
        LobbyChanged();
    }

    public void RequestTeam(int team)
    {
        if (IsHost)
            SetTeam(0, team);
        else
            Send(1, new SetTeamMessage((byte)Math.Clamp(team, 0, MaxSlots - 1)));
    }

    /// <summary>Versus: at least two occupied slots on at least two different teams. Defense: anyone at all.</summary>
    public bool ValidTeams
    {
        get
        {
            var used = Slots.Where(s => s.Kind != NetSlotKind.Empty).ToList();
            if (Mode == MatchMode.Defense)
                return used.Count >= 1;

            int teams = used.Select(s => s.Team).Distinct().Count();

            return used.Count >= 2 && (Options.Preset == MatchPreset.Royale ||
                (Options.Preset == MatchPreset.Siege ? teams == 2 : teams >= 2));
        }
    }

    public bool CanStart => ValidTeams && Slots.All(s => s.Kind != NetSlotKind.Human || s.Ready);
    public MatchOptions Options { get; private set; }
    public int MapSeed { get; private set; }
    public int Revision { get; private set; }
    public byte Countdown { get; private set; }
    private double _countdownTime;

    public void SetOptions(MatchOptions options)
    {
        if (!IsHost || InMatch || options == Options || !options.AllowedIn(Mode))
            return;

        Options = options;
        LobbyChanged();
    }

    public void SetSeed(int seed)
    {
        if (!IsHost || InMatch || seed == MapSeed)
            return;

        MapSeed = seed;
        LobbyChanged();
    }

    public void SwapStart(int index, int position)
    {
        if (!IsHost || InMatch || Options.HideStarts || (uint)index >= Slots.Count ||
            Slots[index].Kind == NetSlotKind.Empty || Slots[index].Position == position)
            return;

        int other = Slots.FindIndex(s => s.Kind != NetSlotKind.Empty && s.Position == position);
        if (other < 0)
            return;

        (Slots[index], Slots[other]) = (Slots[index] with { Position = (byte)position },
            Slots[other] with { Position = Slots[index].Position });
        LobbyChanged();
    }

    public void Choose(LobbyChoice choice, int value, int slot = 0)
    {
        var request = new LobbyChoiceMessage(choice, (byte)value, Revision);
        if (InMatch)
            return;

        if (!IsHost)
            Send(1, request);
        else if (slot == 0 || choice == LobbyChoice.Color)
            ApplyChoice(slot, request);
    }

    private void ApplyChoice(int index, LobbyChoiceMessage request)
    {
        if (InMatch || request.Revision != Revision || (uint)index >= Slots.Count)
            return;

        var slot = Slots[index];

        switch (request.Choice)
        {
            case LobbyChoice.Ready when slot.Kind == NetSlotKind.Human:
                Slots[index] = slot with { Ready = request.Value == 1 };
                if (request.Value != 1)
                    Countdown = 0;
                break;

            case LobbyChoice.Color when slot.Kind != NetSlotKind.Empty && request.Value < 6:
                if (slot.Color == request.Value || Slots.Any(s => s.Kind != NetSlotKind.Empty && s.Color == request.Value))
                    return;

                Slots[index] = slot with { Color = request.Value };
                LobbyChanged();

                return;

            case LobbyChoice.Reroll when slot.Kind == NetSlotKind.Human:
                Slots[index] = slot with { Reroll = request.Value == 1 };

                if (Slots.Count(s => s.Reroll) * 2 > Slots.Count(s => s.Kind == NetSlotKind.Human))
                {
                    SetSeed((int)(GD.Randi() & int.MaxValue));
                    return;
                }
                break;

            default:
                return;
        }

        BroadcastLobby();
    }

    private byte FreeColor(int preferred)
    {
        bool Used(int color) => Slots.Any(s => s.Kind != NetSlotKind.Empty && s.Color == color);

        return (byte)(!Used(preferred) ? preferred : Enumerable.Range(0, 6).First(c => !Used(c)));
    }

    // Only structural edits start a new revision. Concurrent ready/vote packets refer to the same map.
    private void LobbyChanged()
    {
        Revision++;
        Countdown = 0;

        var used = Enumerable.Range(0, Slots.Count).Where(i => Slots[i].Kind != NetSlotKind.Empty)
            .OrderBy(i => Slots[i].Position).ToList();
        var colors = new HashSet<byte>();

        for (int i = 0; i < Slots.Count; i++)
        {
            var slot = Slots[i];
            int pos = used.IndexOf(i);
            byte color = slot.Color;

            if (pos >= 0 && (color >= 6 || !colors.Add(color)))
            {
                color = (byte)Enumerable.Range(0, 6).First(c => !colors.Contains((byte)c) &&
                    !Slots.Any(s => s.Kind != NetSlotKind.Empty && s.Color == c));
                colors.Add(color);
            }

            Slots[i] = slot with
            {
                Color = color,
                Position = pos < 0 ? byte.MaxValue : (byte)pos,
                Ready = slot.Kind == NetSlotKind.Bot,
                Reroll = false
            };
        }

        BroadcastLobby();
    }

    public void BeginCountdown()
    {
        if (!IsHost || InMatch || !CanStart || Countdown != 0)
            return;

        Countdown = 3;
        _countdownTime = 3;
        BroadcastLobby();
    }

    private void UpdateCountdown(double delta)
    {
        if (!IsHost || InMatch || Countdown == 0)
            return;

        _countdownTime -= delta;

        byte next = (byte)Math.Max(0, Math.Ceiling(_countdownTime));
        if (next == Countdown)
            return;

        Countdown = next;

        if (next == 0)
            StartMatch();
        else
            BroadcastLobby();
    }

    /// <summary>Assign factions only to occupied seats, preserving lobby order.</summary>
    private void StartMatch()
    {
        if (!IsHost || InMatch || !CanStart)
            return;

        var factions = Slots.Where(s => s.Kind != NetSlotKind.Empty).ToList();
        int seed = MapSeed;

        for (int i = 0; i < factions.Count; i++)
            factions[i] = factions[i] with
            {
                Position = Options.HideStarts ? byte.MaxValue : factions[i].Position,
                Team = Mode == MatchMode.Defense ? (byte)0 : Options.Preset == MatchPreset.Royale ? (byte)i : factions[i].Team,
            };

        InMatch = true;

        for (int faction = 0; faction < factions.Count; faction++)
        {
            var slot = factions[faction];
            if (slot.Kind != NetSlotKind.Human)
                continue;

            _factionOfPeer[slot.PeerId] = faction;

            string token = GD.Randi().ToString("x8") + GD.Randi().ToString("x8");
            _players[faction] = (token, slot.Name);

            if (slot.PeerId != 1)
                Send(slot.PeerId, new StartMessage(seed, factions, faction, token, Mode: Mode, Options: Options));
        }

        StartedWith = new StartMessage(seed, factions, _factionOfPeer[1], TokenOf(_factionOfPeer[1]), Mode: Mode, Options: Options);
        MatchStarting?.Invoke(StartedWith);
    }

    private void HandleAsHost(int from, NetMessage message)
    {
        switch (message)
        {
            case HelloMessage hello when !_greeted.Contains(from):
                AcceptPlayer(from, hello);
                break;

            case LobbyChoiceMessage choice when !InMatch && _greeted.Contains(from):
                ApplyChoice(Slots.FindIndex(s => s.PeerId == from), choice);
                break;

            case ChatMessage chat when _greeted.Contains(from):
                RelayChat(from, chat);
                break;

            case LinkMessage link when InMatch && _greeted.Contains(from):
                ReceiveLink(from, link);
                break;

            case SetTeamMessage team when !InMatch && Slots.FindIndex(s => s.PeerId == from) is var own and >= 0:
                SetTeam(own, team.Team);
                break;

            case InputMessage or ChecksumMessage or CaughtUpMessage or PauseMessage when InMatch && _greeted.Contains(from):
                if (message is CaughtUpMessage && FactionOf(from) is { } caught)
                    _returning.Remove(caught);
                MessageReceived?.Invoke(from, message);
                break;
        }
    }

    private void AcceptPlayer(int peer, HelloMessage hello)
    {
        if (hello.Version != GameVersion.Network)
        {
            Reject(peer, "NET_REJECT_VERSION");
            return;
        }

        if (InMatch)
        {
            if (ReturningFaction(hello) is not { } faction)
            {
                Reject(peer, "NET_REJECT_STARTED");
                return;
            }

            _greeted.Add(peer);
            _factionOfPeer[peer] = faction;
            _departed.Remove(faction);
            _returning.Add(faction);
            PlayerRejoining?.Invoke(peer, faction);

            return;
        }

        int free = Slots.FindIndex(slot => slot.Kind == NetSlotKind.Empty);

        if (free < 0)
        {
            Reject(peer, "NET_REJECT_FULL");
            return;
        }

        _greeted.Add(peer);
        Slots[free] = Slots[free] with
        {
            Kind = NetSlotKind.Human,
            Name = Trim(hello.Name),
            PeerId = peer,
            Color = FreeColor(free),
        };

        LobbyChanged();
    }

    private void BroadcastLobby()
    {
        var lobby = new LobbyMessage(Slots, Mode, MapSeed, Options, Countdown, Revision);
        foreach (int id in _greeted)
            Send(id, lobby);

        LobbyUpdated?.Invoke();
    }

    private void Reject(int peer, string reason)
    {
        Send(peer, new RejectMessage(reason));

        // Let the message leave before dropping the connection.
        _peer?.DisconnectPeer(peer, force: false);
    }
}
