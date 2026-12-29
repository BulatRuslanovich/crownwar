using System;
using System.Collections.Generic;
using Godot;

namespace Warcrown.Net;

/// <summary>Debug-only network scenarios, compiled out of the Windows release.</summary>
public partial class NetSession
{
    private readonly Queue<(ulong DueMs, int PeerId, int Channel, byte[] Data)> _delayed = new();
    private readonly Random _devRandom = new();
    private ulong _lastDueMs;

    internal int DevLagMs { get; set; }
    internal int DevJitterMs { get; set; }

    internal void StartDevMatch()
    {
        for (int i = 0; i < Slots.Count; i++)
            Slots[i] = Slots[i] with { Ready = true };

        BeginCountdown();
    }

    private bool DelayPacket(int peerId, int channel, byte[] data)
    {
        if (DevLagMs <= 0 && DevJitterMs <= 0)
            return false;

        // Jitter may vary the delay but must preserve packet order.
        int delay = DevLagMs + _devRandom.Next(DevJitterMs + 1);
        _lastDueMs = Math.Max(_lastDueMs, Time.GetTicksMsec() + (ulong)delay);
        _delayed.Enqueue((_lastDueMs, peerId, channel, data));

        return true;
    }

    partial void ResetDelayQueue()
    {
        _delayed.Clear();
        _lastDueMs = 0;
    }

    partial void SendDue()
    {
        while (_peer != null && _delayed.TryPeek(out var next) && next.DueMs <= Time.GetTicksMsec())
        {
            _delayed.Dequeue();
            if (next.PeerId <= 1 || _greeted.Contains(next.PeerId))
                Put(next.PeerId, next.Channel, next.Data);
        }
    }
}
