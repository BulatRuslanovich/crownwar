using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Godot;
using Warcrown.Sim.Core;

namespace Warcrown.Net;

/// <summary>Only successful connections are remembered. Never send rejoin credentials during discovery.</summary>
public static class ServerHistory
{
    private const string Path = "user://servers.cfg";

    public static string[] Load()
    {
        var config = new ConfigFile();
        if (config.Load(Path) != Error.Ok)
            return Array.Empty<string>();
        return ((string[])config.GetValue("lan", "recent", Array.Empty<string>()))
            .Where(a => IPAddress.TryParse(a, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
            .Distinct().Take(8).ToArray();
    }

    public static void Remember(string address)
    {
        var config = new ConfigFile();
        config.SetValue("lan", "recent", Load().Prepend(address).Distinct().Take(8).ToArray());
        config.Save(Path);
    }
}

public sealed record LanGame(string Id, string Address, string HostName, string Version, int Players,
    int FreeSlots, bool InMatch, MatchMode Mode, int Bots, ulong Seen, ulong Verified = 0, double? Ping = null);

/// <summary>Broadcast announcements plus active queries. Each route expires independently.</summary>
public partial class LanDiscovery : Node
{
    private const int DiscoveryPort = 47801;
    private const int QueryPort = 47802;
    private const string Group = "239.255.47.80";
    private const string Magic = "WARCROWN2";
    private const string Query = "WC_FIND|";
    private const ulong ForgetMs = 9000;
    private readonly Dictionary<(string Id, string Address), LanGame> _routes = new();
    private readonly Dictionary<string, ulong> _probes = new();
    private readonly HashSet<string> _targets = new();
    private PacketPeerUdp? _socket;
    private Func<(string Name, int Players, int Free, bool Playing, MatchMode Mode, int Bots)>? _describe;
    private string _id = "";
    private ulong _nextSend;
    private ulong _nextScan;
    private ulong _nextWarning;
    private int _replyBudget;
    private string[] _known = Array.Empty<string>();

    public bool IsListening { get; private set; }
    public bool CanReceiveAnnouncements { get; private set; }
    public bool SendFailed { get; private set; }

    public IEnumerable<LanGame> Games => _routes.Values.GroupBy(g => g.Id).Select(group =>
    {
        // Keep lobby state fresh even if the fastest adapter missed the latest announcement.
        var latest = group.MaxBy(g => g.Seen)!;
        var best = group.OrderBy(g => g.Ping ?? double.MaxValue).ThenByDescending(g => g.Seen).First();
        return latest with { Address = best.Address, Ping = best.Ping };
    });

    public void Listen(string[] known)
    {
        Stop();
        _known = known;
        _socket = new PacketPeerUdp();
        CanReceiveAnnouncements = _socket.Bind(DiscoveryPort, "0.0.0.0") == Error.Ok;
        IsListening = CanReceiveAnnouncements || _socket.Bind(0, "0.0.0.0") == Error.Ok;
        _socket.SetBroadcastEnabled(true);
        Refresh();
    }

    public void Announce(Func<(string Name, int Players, int Free, bool Playing, MatchMode Mode, int Bots)> describe)
    {
        Stop();
        _socket = new PacketPeerUdp();
        IsListening = _socket.Bind(QueryPort, "0.0.0.0") == Error.Ok;
        _socket.SetBroadcastEnabled(true);
        _id = Guid.NewGuid().ToString("N");
        _describe = describe;
        Refresh();
    }

    public void Refresh() => _nextScan = _nextSend = 0;

    public void Stop()
    {
        _socket?.Close();
        _socket = null;
        _describe = null;
        IsListening = CanReceiveAnnouncements = SendFailed = false;
        _routes.Clear();
        _probes.Clear();
        _joined.Clear();
    }

    public override void _ExitTree() => Stop();

    private string Announcement(string nonce)
    {
        var g = _describe!();
        return string.Join('|', Magic, GameVersion.Network, g.Name.Replace('|', '/'), g.Players, g.Free,
            _id, g.Playing ? 1 : 0, (int)g.Mode, g.Bots, nonce);
    }

    public override void _Process(double delta)
    {
        if (_socket == null)
            return;

        ulong now = Time.GetTicksMsec();

        if (now >= _nextScan)
        {
            ScanAdapters();
            _nextScan = now + 10000;
        }

        if (now >= _nextSend)
        {
            SendFailed = false;
            _replyBudget = 64;

            foreach (var key in _routes.Keys.ToArray())
            {
                var route = _routes[key];

                if (now - route.Seen >= ForgetMs)
                    _routes.Remove(key);
                else if (now - route.Verified > 4000 && route.Ping != null)
                    _routes[key] = route with { Ping = null };
            }

            if (_describe != null)
            {
                var packet = Encoding.UTF8.GetBytes(Announcement(""));
                foreach (string address in _targets)
                    Send(address, DiscoveryPort, packet);
            }
            else if (IsListening)
            {
                foreach (var key in _probes.Where(p => now - p.Value > 3000).Select(p => p.Key).ToArray())
                    _probes.Remove(key);

                string nonce = GD.Randi().ToString("x8");
                _probes[nonce] = now;

                var packet = Encoding.ASCII.GetBytes(Query + nonce);

                foreach (string address in _targets.Append(Group).Append("127.0.0.1")
                    .Concat(_known).Concat(_routes.Values.Select(g => g.Address)).Distinct())
                    Send(address, QueryPort, packet);
            }

            _nextSend = now + 1000;
        }

        for (int i = 0; IsListening && i < 128 && _socket.GetAvailablePacketCount() > 0; i++)
        {
            var bytes = _socket.GetPacket();
            if (bytes.Length > 256)
                continue;

            string address = _socket.GetPacketIP();
            string text = Encoding.UTF8.GetString(bytes);

            if (_describe != null)
            {
                if (_replyBudget > 0 && text.Length == Query.Length + 8 && text.StartsWith(Query, StringComparison.Ordinal)
                    && text[Query.Length..].All(Uri.IsHexDigit))
                {
                    _replyBudget--;
                    Send(address, _socket.GetPacketPort(), Encoding.UTF8.GetBytes(Announcement(text[Query.Length..])));
                }
            }
            else
                Receive(text, address, now);
        }
    }

    private void Receive(string text, string address, ulong now)
    {
        var p = text.Split('|');

        // Older hosts can still be listed as incompatible instead of silently vanishing.
        if (p.Length == 8 && p[0] == "WARCROWN1" && p[6].Length == 8 && p[6].All(Uri.IsHexDigit))
            p = new[] { Magic, p[1] + "/1", p[2], p[3], p[4], p[6].PadLeft(32, '0'), p[7], "0", "0", "" };

        if (p.Length != 10 || p[0] != Magic || p[1].Length > 48 || p[2].Length > 16 || text.Any(char.IsControl)
            || !Guid.TryParseExact(p[5], "N", out _) || p[6] is not ("0" or "1")
            || !int.TryParse(p[3], out int players) || players is < 1 or > NetSession.MaxSlots
            || !int.TryParse(p[4], out int free) || free is < 0 or > NetSession.MaxSlots
            || !int.TryParse(p[8], out int bots) || bots is < 0 or > NetSession.MaxSlots
            || players + free + bots > NetSession.MaxSlots
            || !byte.TryParse(p[7], out byte mode) || !Enum.IsDefined((MatchMode)mode))
            return;

        var key = (p[5], address);
        if (!_routes.TryGetValue(key, out var old) && _routes.Count >= 128)
            return;

        double? ping = old?.Ping;
        ulong verified = old?.Verified ?? 0;

        if (p[9].Length != 0)
        {
            if (!_probes.TryGetValue(p[9], out ulong sent) || now - sent > 3000)
                return;
            if (verified != 0 && verified >= sent)
                return; // Several broadcast paths may answer the same probe.

            double sample = Math.Max(1, (double)(now - sent));
            ping = ping is double previous ? previous * 0.6 + sample * 0.4 : sample;
            verified = now;
        }

        _routes[key] = new LanGame(p[5], address, p[2], p[1], players, free, p[6] == "1",
            (MatchMode)mode, bots, now, verified, ping);
    }

    private void Send(string address, int port, byte[] packet)
    {
        var error = _socket!.SetDestAddress(address, port);
        if (error == Error.Ok)
            error = _socket.PutPacket(packet);
        if (error == Error.Ok)
            return;

        SendFailed = true;

        if (Time.GetTicksMsec() >= _nextWarning)
        {
            GD.PushWarning($"LAN UDP {address}:{port}: {error}");
            _nextWarning = Time.GetTicksMsec() + 10000;
        }
    }

    private readonly HashSet<string> _joined = new();

    private void ScanAdapters()
    {
        _targets.Clear();
        _targets.Add("255.255.255.255");

        try
        {
            // Godot uses the system interface ID on Windows, not the friendly adapter name.
            var interfaces = IP.GetLocalInterfaces();

            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;

                foreach (var ip in adapter.GetIPProperties().UnicastAddresses)
                {
                    if (ip.Address.AddressFamily != AddressFamily.InterNetwork || ip.PrefixLength is <= 0 or >= 31)
                        continue;

                    byte[] address = ip.Address.GetAddressBytes();
                    byte[] mask = ip.IPv4Mask.GetAddressBytes();

                    for (int i = 0; i < address.Length; i++)
                        address[i] |= (byte)~mask[i];

                    _targets.Add(new IPAddress(address).ToString());

                    if (_describe == null || !IsListening || !adapter.SupportsMulticast)
                        continue;

                    foreach (var device in interfaces)
                    {
                        string name = device["name"].AsString();

                        if (!_joined.Contains(name) && device["addresses"].AsStringArray().Contains(ip.Address.ToString())
                            && _socket!.JoinMulticastGroup(Group, name) == Error.Ok)
                            _joined.Add(name);
                    }
                }
            }
        }
        catch (NetworkInformationException ex)
        {
            GD.PushWarning($"LAN adapter scan: {ex.Message}");
        }
    }

    public static IEnumerable<string> LocalAddresses() =>
        IP.GetLocalAddresses().Where(a => a.Split('.').Length == 4 && !a.StartsWith("127.") && !a.StartsWith("169.254."));
}
