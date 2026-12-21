using System.Linq;
using Godot;
using Warcrown.Net;
using Warcrown.Sim.AI;
using Warcrown.Sim.Net;
using Warcrown.UI;

namespace Warcrown.Core;

/// <summary>Network games: the session from the network menu through the lobby to the match, and what happens when it fails.</summary>
public partial class Main
{
    private NetSession Session()
    {
        if (_session != null)
            return _session;
        _session = new NetSession { Name = "NetSession" };
        AddChild(_session);
        // Session events can fire inside a button handler of the very screen they replace,
        // so screen switches are deferred to the end of the frame.
        _session.LobbyUpdated += () => Callable.From(OnLobbyUpdated).CallDeferred();
        _session.MatchStarting += start => Callable.From(() => StartNetworkMatch(start)).CallDeferred();
        _session.Failed += reason => Callable.From(() => OnSessionFailed(reason)).CallDeferred();
        return _session;
    }

    private void EndSession()
    {
        if (_session == null)
            return;
        _session.Close();
        _session.QueueFree();
        _session = null;
    }

    private void ShowNetMenu(string? problemKey, NetSession.ReturnTarget? target = null)
    {
        GetTree().Paused = false;
        EnsureBackdrop();
        var menu = NetMenuScene.Instantiate<NetMenu>();
        menu.Initialize(Session(), problemKey);
        menu.LogDiscovery = _devNetLog;
        menu.BackRequested += ShowMenu;
        Replace(menu);
        if (target != null)
            menu.BeginRetry(target);
    }

    private void OnLobbyUpdated()
    {
        if (_session == null || _session.InMatch)
            return;
        if (_screen is NetMenu)
        {
            var lobby = LobbyScene.Instantiate<Lobby>();
            lobby.Initialize(_session);
            lobby.LeaveRequested += () =>
            {
                _session?.Close();
                ShowNetMenu(null);
            };
            Replace(lobby);
        }
        if (_devAutoStartPlayers > 0 && _session.IsHost)
            DevAutoStart(_session);
    }

    private void StartNetworkMatch(StartMessage start)
    {
        if (_session == null || !_session.InMatch)
            return;
        var slots = start.Slots.Select(s => new SlotConfig(
            s.Kind == NetSlotKind.Bot ? SlotKind.Bot : SlotKind.Human, s.Name, (BotDifficulty)s.Difficulty, s.Team, s.Color, s.Position)).ToList();
        var driver = new NetMatchDriver(_session, start) { LogChecksums = _devNetLog };
        var match = CreateMatch(new MatchConfig(slots, start.Seed, start.YourFaction, Mode: start.Mode, Options: start.Options), driver);
        match.MenuRequested += ShowMenu;
        if (_devAutoplay)
            match.AddBot(match.LocalFactionId, BotDifficulty.Hard).CommandSink = match.Issue;
        if (_devPauseTest)
        {
            // Dev: this player pauses the match for everyone at 20 s and resumes it at 26 s.
            GetTree().CreateTimer(20.0).Timeout += () => { if (IsInstanceValid(match)) match.SetPaused(true); };
            GetTree().CreateTimer(26.0, processAlways: true).Timeout += () => { if (IsInstanceValid(match)) match.SetPaused(false); };
        }
        if (_devDiplomacyTest)
            DevDiplomacyTest(match);
        if (_session.LocalTest)
            SocialMatchTest(match, start);
    }

    /// <summary>Only a dropped client in a live match should retry automatically.</summary>
    private void OnSessionFailed(string reasonKey)
    {
        if (_session == null)
            return;
        if (_screen is NetMenu menu && menu.RetryFailed(reasonKey))
            return;
        if (_screen is MatchController { Sim.IsOver: false } && reasonKey == "NET_HOST_LEFT"
            && _session.LostMatch is { } target)
        {
            ShowNetMenu(null, target);
        }
        else if (_screen is MatchController match)
            match.ShowNetworkProblem(reasonKey);
        else
            ShowNetMenu(reasonKey);
    }
}
