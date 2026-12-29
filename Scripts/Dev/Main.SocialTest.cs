using Godot;
using System.Linq;
using Warcrown.Net;
using Warcrown.Dev;
using Warcrown.Sim.Core;
using Warcrown.Sim.Net;
using Warcrown.UI;

namespace Warcrown.Core;

/// <summary>Debug loopback exercise for three copies with --net-social-test. Uses normal lobby operations
/// and lockstep commands. No LAN advert, no skip-ready or direct simulation edits.</summary>
public partial class Main
{
    private void StartSocialTest(NetSession session)
    {
        session.LocalTest = true;
        session.ChatReceived += (name, text, team) => GD.Print($"[social] chat {name} team={team} {text}");
        session.Failed += reason => GD.PushError($"[social] {reason}");

        bool configured = false, voted = false, ready = false, counting = false;
        session.LobbyUpdated += () =>
        {
            GD.Print($"[social] lobby rev={session.Revision} humans={session.Slots.Count(s => s.Kind == NetSlotKind.Human)}");
            if (session.InMatch || session.Slots.Count(s => s.Kind == NetSlotKind.Human) != 3)
                return;

            int local = session.Slots.FindIndex(s => s.PeerId == session.LocalPeerId);

            if (session.IsHost && !configured)
            {
                configured = true;
                session.SetTeam(1, 0);
                session.SetOptions(new MatchOptions(MatchPreset.Sandbox, SandboxGold: 1500, ExtraCap: 20));
                session.SwapStart(0, 1);
                session.Choose(LobbyChoice.Color, 5);
                session.Say("Все на месте?  [b]01[/b]", false);
                session.SetSeed(11);

                return;
            }

            if (session.MapSeed == 11 && !voted && local is 0 or 1)
            {
                voted = true;
                session.Choose(LobbyChoice.Reroll, 1);
                if (local == 1)
                    session.Say("Готов к голосованию", false);
            }

            if (session.IsHost && voted && session.MapSeed != 11 && session.MapSeed != 42)
            {
                GD.Print("[social] rerolled");
                session.SetSeed(42);
                return;
            }

            if (session.MapSeed != 42)
                return;

            if (!ready)
            {
                ready = true;
                session.Choose(LobbyChoice.Ready, 1);
            }

            if (session.CanStart && session.IsHost && !counting)
            {
                counting = true;
                GD.Print("[social] all ready");
                session.BeginCountdown();
            }

            if (session.Countdown > 0)
                GD.Print($"[social] countdown {session.Countdown}");
        };
    }

    private void SocialMatchTest(MatchController match, StartMessage start)
    {
        int me = match.LocalFactionId;
        GD.Print($"[social] start {me} seed={start.Seed} positions={string.Join(",", start.Slots.Select(s => s.Position))} " +
                 $"colors={string.Join(",", start.Slots.Select(s => s.Color))} rejoin={start.Rejoin}");

        if (start.Rejoin || start.Slots.Count != 3)
            return;

        void At(double seconds, System.Action action) =>
            GetTree().CreateTimer(seconds).Timeout += () => { if (IsInstanceValid(match) && match.IsInsideTree()) action(); };

        // Optional mid-match captures keep the simulation running across the short pending-order window.
        var captures = DevTools.Arg(OS.GetCmdlineUserArgs(), "--social-frames");

        if (captures != null && DisplayServer.GetName() != "headless")
        {
            void Capture(double seconds, string state) => At(seconds, async () =>
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var frame = GetViewport().GetTexture().GetImage();
                var result = frame.SavePng($"{captures}-{state}.png");
                if (result != Error.Ok)
                    GD.PushError($"[social] capture {state}: {result}");
            });

            Capture(4.09, "pending");
            Capture(6.14, "chat");
            Capture(10.2, "players");

            // One link stalls while the other client is still hearing from the host.
            At(10.5, () =>
            {
                match.GetNode<Scoreboard>("Hud/Scoreboard").Pinned = false;
                match.GetNode<Hud>("Hud").Diplomacy.Hide();

                if (me != 1 || _session == null)
                    return;

                int previous = _session.DevLagMs;
                _session.DevLagMs = 2800;
                At(0.8, () => { if (_session != null) _session.DevLagMs = previous; });
            });
            Capture(12.5, "waiting");
        }

        var units = match.Sim.Units.Where(u => u.FactionId == me).Select(u => u.Id).ToArray();
        var castle = match.Sim.GetBuilding(match.Sim.GetFaction(me)!.CapitalId)!;
        At(1, () => _session?.Say("Начинаем!", false));
        At(6, () =>
        {
            var key = new InputEventKey { Pressed = true, Keycode = Key.Enter, PhysicalKeycode = Key.Enter, ShiftPressed = true };
            GetViewport().PushInput(key, inLocalCoords: true);
        });
        At(6.3, () =>
        {
            if (GetViewport().GuiGetFocusOwner() is LineEdit chat)
            {
                chat.Text = "Проверка " + me;
                GetViewport().PushInput(new InputEventKey { Pressed = true, Keycode = Key.Enter, PhysicalKeycode = Key.Enter }, inLocalCoords: true);
            }
            else
                GD.PushError("[social] chat has no focus");
        });
        At(2, () => _session?.Say(me == 2 ? "RIVAL_PRIVATE" : "ALLY_PRIVATE", true));

        if (me == 0)
        {
            At(3, () => match.Issue(new AidCommand(me, 1, AidKind.Transfer, 100, [])));
            At(4, () => match.Issue(new AidCommand(me, 1, AidKind.Lend, 0, units.Take(1).ToArray())));
            At(5, () => match.Issue(new AidCommand(me, 1, AidKind.Caravan, 250, [])));
            At(8, () => match.Issue(new AidCommand(me, 1, AidKind.Recall, 0, [])));
            At(9, () => match.GetNode<Hud>("Hud").Diplomacy.Toggle());
        }
        else
        {
            if (me == 1)
                At(3, () => match.Issue(new AidCommand(me, 0, AidKind.Request, 100, [])));

            At(4, () =>
            {
                if (captures != null)
                {
                    DevTools.SelectFirst(match, "castle");
                    var mine = match.Sim.Deposits.FirstOrDefault(d => match.Sim.CanBuild(me, "mine", d.Anchor) == BuildError.None);

                    if (mine != null)
                        match.Issue(new BuildCommand(me, "mine", mine.Anchor));
                    else
                    {
                        var site = Enumerable.Range(0, 13 * 13).Select(i => new Sim.World.Cell(
                            castle.Anchor.X + i % 13 - 5, castle.Anchor.Y + i / 13 - 5))
                            .FirstOrDefault(cell => match.Sim.CanBuild(me, "barracks", cell) == BuildError.None);
                        if (site != default)
                            match.Issue(new BuildCommand(me, "barracks", site));
                    }
                }

                match.Issue(new RecruitCommand(me, castle.Id, "infantry"));
                match.Issue(new MoveCommand(me, units, castle.Position + new System.Numerics.Vector2(4, 3)));
                GD.Print($"[social] pending {match.Net!.Orders.Count} reserved {match.Net.ReservedGold}");
            });
            At(8, () => GD.Print($"[social] processed {match.Net!.Orders.Count} reserved {match.Net.ReservedGold}"));
            At(9, () => match.GetNode<Scoreboard>("Hud/Scoreboard").Pinned = true);
        }
    }
}
