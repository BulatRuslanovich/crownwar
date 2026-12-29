using System.Globalization;
using System.Linq;
using Godot;
using Warcrown.Dev;
using Warcrown.Net;
using Warcrown.Online;
using Warcrown.Sim.AI;
using Warcrown.Sim.Net;
using Warcrown.UI;

namespace Warcrown.Core;

/// <summary>Developer options of the application root (debug builds only): asset export, scripted network tests, smoke runs, screenshots.</summary>
public partial class Main
{
    // Dev options for testing network games with two copies on one PC (see StartDevNetwork).
    private int _devAutoStartPlayers;
    private bool _devAutoplay;
    private bool _devNetLog;
    private bool _devPauseTest;
    private bool _devDiplomacyTest;
    private int[]? _devTeams;

    /// <summary>--export-art / --export-sounds: writes the generated assets and quits; true if it did.</summary>
    private bool RunDevExport(string[] args)
    {
        if (DevTools.Arg(args, "--export-kingdoms") is { } spriteDirectory)
        {
            ArtGenerator.ExportKingdoms(spriteDirectory);
            GD.Print("Kingdom art exported");
            GetTree().Quit();

            return true;
        }

        if (DevTools.Arg(args, "--export-art") is { } previewDirectory)
        {
            ArtGenerator.ExportAll(ProjectSettings.GlobalizePath("res://"), previewDirectory);
            GD.Print("Art exported");
            GetTree().Quit();

            return true;
        }

        if (DevTools.Arg(args, "--export-sounds") is { } soundDirectory)
        {
            Audio.SoundBank.ExportAll(soundDirectory);
            GetTree().Quit();
            return true;
        }

        return false;
    }

    /// <summary>Demo or network options start a match (or a network game) without the menu; true if they did.</summary>
    private bool StartFromDevOptions(string[] args)
    {
        if (DevTools.Arg(args, "--screenshot") != null)
        {
            // Preview a layout without changing the saved display and language preferences.
            if (DevTools.Arg(args, "--screenshot-size")?.Split('x') is [var w, var h]
                && int.TryParse(w, out int width) && int.TryParse(h, out int height) && width > 0 && height > 0)
            {
                GetWindow().Mode = Window.ModeEnum.Windowed;
                GetWindow().Size = new Vector2I(width, height);
            }

            var lang = DevTools.Arg(args, "--screenshot-lang");
            if (lang is "en" or "ru")
                TranslationServer.SetLocale(lang);
        }

        if (DevTools.WantsDirectStart(args))
            DevTools.Apply(StartMatch(DevTools.DirectStartConfig(args)), args);
        else if (DevTools.WantsNetwork(args))
            StartDevNetwork(args);
        else
            return false;

        return true;
    }

    /// <summary>Options that run on their own once the first screen is up: the help screen, the smoke run, a screenshot.</summary>
    private void ScheduleDevRuns(string[] args)
    {
        if (DevTools.Has(args, "--no-music"))
            _music.SetProcess(false);

        if (_screen is MainMenu menu)
        {
            if (DevTools.Has(args, "--show-defense"))
                menu.GetNode<Button>("Center/Panel/Rows/Modes/Defense").ButtonPressed = true;

            if (DevTools.Has(args, "--show-help"))
                Callable.From(menu.ShowHelp).CallDeferred();

            if (int.TryParse(DevTools.Arg(args, "--show-help"), out int chapter))
            {
                menu.ShowHelp();
                var chapters = menu.GetNode<Control>("HowToPlay/Center/Panel/Rows/Chapters");
                if (chapter >= 1 && chapter <= chapters.GetChildCount())
                {
                    var button = chapters.GetChild<Button>(chapter - 1);
                    button.ButtonPressed = true;
                    button.EmitSignal(BaseButton.SignalName.Pressed);
                    button.GrabFocus();
                }
            }

            if (DevTools.Has(args, "--show-settings"))
                menu.GetNode<Button>("Center/Panel/Rows/Utilities/Settings").EmitSignal(BaseButton.SignalName.Pressed);
        }

        if (DevTools.Has(args, "--smoke-flow"))
            _ = RunSmokeFlow();
        else if (DevTools.Has(args, "--smoke-rooms"))
            _ = RunRoomSmoke();

        if (DevTools.Arg(args, "--screenshot") is { } screenshot)
        {
            double delay = double.Parse(DevTools.Arg(args, "--screenshot-delay") ?? "2", CultureInfo.InvariantCulture);
            _ = TakeScreenshotAndQuit(screenshot, delay, DevTools.Arg(args, "--demo-select"), DevTools.Has(args, "--hover-info"));
        }
    }

    /// <summary>
    /// Dev (--net-diplo-test, on both copies): the host offers the other player peace at 6 s, the guest accepts at
    /// 12 s (the offer pop-up shows meanwhile), the host opens the diplomacy panel at 22 s and declares war at 24 s.
    /// </summary>
    private void DevDiplomacyTest(MatchController match)
    {
        int me = match.LocalFactionId;
        int other = match.Config.Slots.Select((s, i) => (s, i)).First(p => p.s.Kind == SlotKind.Human && p.i != me).i;

        void At(double seconds, System.Action action) =>
            GetTree().CreateTimer(seconds).Timeout += () => { if (IsInstanceValid(match)) action(); };

        if (_session!.IsHost)
        {
            At(6, () => match.Issue(new Sim.Core.ProposePeaceCommand(me, other)));
            At(22, () => match.GetNode<UI.Hud>("Hud").Diplomacy.Visible = true);
            At(24, () => match.Issue(new Sim.Core.DeclareWarCommand(me, other)));
        }
        else
        {
            At(12, () => match.Issue(new Sim.Core.AnswerPeaceCommand(me, other, Accept: true)));
        }
    }

    /// <summary>
    /// Dev-only, for two copies on one PC: --net-browse opens the network menu; --net-host or --net-join=ADDRESS
    /// skip the menus; --net-relay=URL uses rooms and --net-join=CODE. --net-players=N
    /// makes the host start once N players are in (open slots become Hard bots), --net-teams=0,0,1,1 sets the
    /// slots' teams; --net-diplo-test plays a scripted round of diplomacy (see DevDiplomacyTest); --net-autoplay lets a bot
    /// play the local faction through the network; --net-log prints checksums to compare the copies' logs;
    /// --net-lag=MS[,JITTER] holds this copy's outgoing packets back (a poor link on one PC; ENet's ping does not see it);
    /// --net-resume hosts the saved match again (as after a crash), if there is one; --net-pause-test pauses the
    /// match from this copy at 20 s and resumes it at 26 s; --net-defense hosts a Defense match (no bots).
    /// </summary>
    private void StartDevNetwork(string[] args)
    {
        _devAutoplay = DevTools.Has(args, "--net-autoplay");
        _devNetLog = DevTools.Has(args, "--net-log");
        _devPauseTest = DevTools.Has(args, "--net-pause-test");
        _devDiplomacyTest = DevTools.Has(args, "--net-diplo-test");

        string name = DevTools.Arg(args, "--net-name") ?? GameSettings.Instance?.PlayerName ?? PlayerNames.Fallback;
        ShowNetMenu(null);

        if (DevTools.Has(args, "--net-social-test"))
            StartSocialTest(Session());

        if (DevTools.Arg(args, "--net-lag") is { } lag)
        {
            var parts = lag.Split(',').Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            Session().DevLagMs = parts[0];
            Session().DevJitterMs = parts.Length > 1 ? parts[1] : 0;
        }

        if (DevTools.Has(args, "--net-browse"))
            return;

        string? endpoint = DevTools.Arg(args, "--net-relay");
        var relay = endpoint == null ? null : RoomAddress.ParseServer(endpoint);
        if (endpoint != null && relay == null)
        {
            GD.PushError("Invalid relay endpoint");
            return;
        }

        if (relay != null)
            Session().Failed += reason => GD.PushError($"[room] {reason}");

        if (DevTools.Has(args, "--net-resume") && Net.MatchSaveStore.TryLoad() is { } save)
        {
            if (relay != null)
            {
                if (!Session().HostOnline(relay, name, save))
                    GD.PushError("This match was saved on a different server.");
                return;
            }

            var resumed = Session().HostResume(name, save);
            if (resumed != Error.Ok)
                GD.PushError($"Could not resume: {resumed}");
            return;
        }

        if (DevTools.Arg(args, "--net-join") is { } address)
        {
            if (relay == null)
                Session().Join(address, name);
            else if (RoomAddress.Parse(relay.AbsoluteUri, address) is { } room)
                Session().JoinOnline(room, name);
            else
                GD.PushError("Invalid room code");
            return;
        }

        _devAutoStartPlayers = Session().LocalTest ? 0 : int.Parse(DevTools.Arg(args, "--net-players") ?? "2", CultureInfo.InvariantCulture);
        _devTeams = DevTools.Arg(args, "--net-teams")?.Split(',').Select(t => int.Parse(t, CultureInfo.InvariantCulture)).ToArray();

        if (relay != null)
        {
            var session = Session();
            void RoomOpened()
            {
                session.LobbyUpdated -= RoomOpened;
                GD.Print($"[room] {session.Room?.DisplayCode}");
                if (DevTools.Has(args, "--net-defense"))
                    session.SetMode(Sim.Core.MatchMode.Defense);
            }

            session.LobbyUpdated += RoomOpened;
            session.HostOnline(relay, name);
            return;
        }

        var error = Session().Host(name);

        if (error != Error.Ok)
            GD.PushError($"Could not host: {error}");
        else if (DevTools.Has(args, "--net-defense"))
            Session().SetMode(Sim.Core.MatchMode.Defense);
    }

    private void RunNetworkChecks(MatchController match, StartMessage start)
    {
        if (_devAutoplay)
            match.AddBot(match.LocalFactionId, BotDifficulty.Hard).CommandSink = match.Issue;

        if (_devPauseTest)
        {
            GetTree().CreateTimer(20.0).Timeout += () => { if (IsInstanceValid(match)) match.SetPaused(true); };
            GetTree().CreateTimer(26.0).Timeout += () => { if (IsInstanceValid(match)) match.SetPaused(false); };
        }

        if (_devDiplomacyTest)
            DevDiplomacyTest(match);

        if (_session!.LocalTest)
            SocialMatchTest(match, start);
    }

    private void DevAutoStart(NetSession session)
    {
        if (session.Slots.Count(s => s.Kind == NetSlotKind.Human) < _devAutoStartPlayers)
            return;

        _devAutoStartPlayers = 0;

        for (int i = 0; i < session.Slots.Count; i++)
        {
            if (session.Slots[i].Kind == NetSlotKind.Empty)
                session.SetSlot(i, NetSlotKind.Bot, BotDifficulty.Hard);
            if (_devTeams != null && i < _devTeams.Length)
                session.SetTeam(i, _devTeams[i]);
        }

        session.StartDevMatch();
    }

    private async System.Threading.Tasks.Task TakeScreenshotAndQuit(string path, double delay, string? selectType, bool hoverInfo)
    {
        // Process even while the game is paused, so paused screens can be captured too.
        await ToSignal(GetTree().CreateTimer(delay, processAlways: true), SceneTreeTimer.SignalName.Timeout);

        if (selectType != null && _screen is MatchController match)
        {
            DevTools.SelectFirst(match, selectType);
            await ToSignal(GetTree().CreateTimer(0.2, processAlways: true), SceneTreeTimer.SignalName.Timeout);

            if (hoverInfo)
            {
                // The cursor on the panel's "i", long enough for its tooltip to show.
                // A motion event pushed into the viewport: warping the real cursor does nothing in an unfocused window.
                var about = match.GetNode<Control>("Hud/BuildingPanel/Rows/TitleRow/About");
                var at = about.GetGlobalRect().GetCenter();
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
                await ToSignal(GetTree().CreateTimer(1.2, processAlways: true), SceneTreeTimer.SignalName.Timeout);
            }
        }

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

        using var image = GetViewport().GetTexture().GetImage();
        var error = image.SavePng(path);
        GD.Print($"Screenshot saved to {path}: {error}");
        QuitGame();
    }
}
