using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using Warcrown.Sim.Net;

namespace Warcrown.Net;

/// <summary>Out-of-band chat and connection information, never recorded in the lockstep stream.</summary>
public partial class NetSession
{
    private readonly Dictionary<int, ulong> _lastChat = new();
    private readonly Dictionary<int, ulong> _lastPacket = new();
    private readonly Dictionary<int, LinkMessage> _links = new();
    private readonly Dictionary<int, int> _reportedDelay = new();
    private readonly HashSet<int> _returning = new();
    private double _linkTime;
    private ulong _lastHostReport;
    internal Func<int, bool>? NeedsInput { get; set; }
    public int LocalDelay { get; set; }
    public event Action<string, string, bool>? ChatReceived;

    public LinkMessage? LinkStatus(int faction) => _links.GetValueOrDefault(faction);

    // When the host is waiting on a third player there are no frames, but connection reports still arrive.
    public int HostSilence => Math.Min(Silence(1), (int)Math.Min(Time.GetTicksMsec() - _lastHostReport, 60000UL));

    private int Silence(int peer) => _lastPacket.TryGetValue(peer, out ulong last)
        ? (int)Math.Min(Time.GetTicksMsec() - last, 60000UL) : 0;

    private void ResetSocial()
    {
        _links.Clear();
        _reportedDelay.Clear();
        _lastChat.Clear();
        _lastPacket.Clear();
        _returning.Clear();
        LocalDelay = 0;
        _linkTime = 0;
        _lastHostReport = 0;
        NeedsInput = null;
    }

    private static string CleanLine(string text)
    {
        var line = new StringBuilder();
        int bytes = 0;

        foreach (var rune in text.Trim().EnumerateRunes())
        {
            if (Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029)
                continue;

            bytes += rune.Utf8SequenceLength;

            if (bytes > 240)
                break;

            line.Append(rune);
        }

        return line.ToString();
    }

    public void Say(string text, bool team)
    {
        var message = new ChatMessage(-1, CleanLine(text), team && InMatch);
        if (message.Text.Length == 0)
            return;

        if (IsHost)
            RelayChat(1, message);
        else
            Send(1, message);
    }

    private void RelayChat(int peer, ChatMessage request)
    {
        int sender = InMatch ? FactionOf(peer) ?? -1 : Slots.FindIndex(s => s.PeerId == peer);
        if (sender < 0 || _lastChat.TryGetValue(peer, out ulong last) && Time.GetTicksMsec() - last < 350)
            return;

        var line = new ChatMessage(sender, CleanLine(request.Text), request.Team && InMatch);
        if (line.Text.Length == 0)
            return;

        _lastChat[peer] = Time.GetTicksMsec();

        if (!line.Team)
        {
            ShowChat(line);

            foreach (int id in _greeted)
                Send(id, line);

            return;
        }

        var players = StartedWith!.Slots;
        foreach (var (id, faction) in _factionOfPeer)
        {
            if (players[faction].Team != players[sender].Team)
                continue;

            if (id == 1)
                ShowChat(line);
            else
                Send(id, line);
        }
    }

    private void ShowChat(ChatMessage line)
    {
        var slots = StartedWith?.Slots ?? Slots;
        if ((uint)line.Sender < slots.Count)
            ChatReceived?.Invoke(slots[line.Sender].Name, line.Text, line.Team);
    }

    private void ReceiveLink(int peer, LinkMessage status)
    {
        if (!IsHost)
        {
            _lastHostReport = Time.GetTicksMsec();
            if ((uint)status.Faction < MaxSlots)
                _links[status.Faction] = status;
            return;
        }

        if (FactionOf(peer) is { } faction)
            _reportedDelay[faction] = Math.Clamp(status.Delay, LockstepPeer.MinInputDelay, LockstepPeer.MaxInputDelay);
    }

    private void UpdateLinks(double delta)
    {
        if (_peer == null || (_linkTime -= delta) > 0)
            return;

        _linkTime = 0.75;

        if (!IsHost)
        {
            if (InMatch)
                Send(1, new LinkMessage(-1, 0, 0, LocalDelay, 0, false));
            return;
        }

        var slots = StartedWith?.Slots ?? Slots;

        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].Kind != NetSlotKind.Human)
                continue;

            int peer = InMatch ? _factionOfPeer.FirstOrDefault(e => e.Value == i).Key : slots[i].PeerId;
            var measured = peer > 1 ? LinkTo(peer) : null;
            var status = new LinkMessage(i, peer == 1 ? 0 : (int)(measured?.RoundTrip ?? -1),
                (int)(measured?.Variance ?? 0), peer == 1 ? LocalDelay : _reportedDelay.GetValueOrDefault(i),
                peer > 1 && NeedsInput?.Invoke(i) == true ? Silence(peer) : 0, _returning.Contains(i));
            _links[i] = status;

            foreach (int id in _greeted)
                Send(id, status);
        }
    }
}
