using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Warcrown.Net;
using Warcrown.Sim.AI;
using Warcrown.UI;

namespace Warcrown.Core;

/// <summary>Exercise the same controls as a player. Run with --smoke-flow in a debug build.</summary>
public partial class Main
{
    private async Task RunSmokeFlow()
    {
        try
        {
            await WaitForUi(0.5);
            CheckBackgroundMode();
            await TestNetworkMenu();

            var match = StartTestBattle();
            await TestBattleControls(match);
            await TestSoloDefense();
            GD.Print("Smoke flow finished");
            QuitGame();
        }
        catch (Exception error)
        {
            GD.PushError($"Smoke flow failed. {error}");
            GetTree().Quit(1);
        }
    }

    private async Task WaitForUi(double seconds = 0.3) =>
        await ToSignal(GetTree().CreateTimer(seconds, processAlways: true), SceneTreeTimer.SignalName.Timeout);

    private static void Check(bool success, string message)
    {
        if (!success)
            throw new InvalidOperationException(message);
    }

    private Control MenuRows => _ui.GetNode<Control>("MainMenu/Center/Panel/Rows");

    private void CheckBackgroundMode()
    {
        int original = Engine.MaxFps;
        _Notification((int)NotificationApplicationFocusOut);
        _Notification((int)NotificationApplicationFocusOut);
        Check(Engine.MaxFps is > 0 and <= 30 && !_backdrop!.CanProcess(), "Inactive menu still running.");

        _Notification((int)NotificationApplicationFocusIn);
        Check(Engine.MaxFps == original && _backdrop!.CanProcess(), "Menu did not resume.");
    }

    /// <summary>Optional live test: exercise both sides of the Internet menu on the configured service.</summary>
    private async Task RunRoomSmoke()
    {
        try
        {
            await WaitForUi();
            MenuRows.GetNode<Button>("Network").EmitSignal(BaseButton.SignalName.Pressed);
            var menu = _screen!.GetNode<Control>("Center/Panel/Rows");
            menu.GetNode<Button>("Modes/Online").EmitSignal(BaseButton.SignalName.Pressed);
            menu.GetNode<Button>("Host").EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForNetwork(() => _screen is Lobby);

            var room = Session().Room!;
            var invite = _screen!.GetNode<Button>("Center/Panel/Rows/RoomInvitation");
            Check(invite.Text.Contains(room.DisplayCode), "The lobby did not show the room code.");
            _screen.GetNode<Button>("Center/Panel/Rows/Buttons/Leave").EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForUi();

            var host = new NetSession();
            AddChild(host);
            host.HostOnline(room.Server, "Host");
            await WaitForNetwork(() => host.LocalPeerId == 1);

            menu = _screen!.GetNode<Control>("Center/Panel/Rows");
            var input = menu.GetNode<LineEdit>("AddressRow/Address");
            input.Text = host.Room!.Invitation;
            input.EmitSignal(LineEdit.SignalName.TextChanged, input.Text);
            menu.GetNode<Button>("AddressRow/Join").EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForNetwork(() => _screen is Lobby);

            Check(Session().LocalPeerId == 2 && Session().Room == host.Room, "Joined the wrong room.");
            Check(host.Slots.Count(slot => slot.Kind == Sim.Net.NetSlotKind.Human) == 2, "Host did not admit player.");
            GD.Print("Internet room smoke finished");
            Session().Close();
            host.Close();
            host.QueueFree();
            QuitGame();
        }
        catch (Exception error)
        {
            GD.PushError($"Internet room smoke failed. {error}");
            GetTree().Quit(1);
        }
    }

    private async Task WaitForNetwork(Func<bool> ready)
    {
        ulong deadline = Time.GetTicksMsec() + 25000;
        while (!ready())
        {
            Check(Time.GetTicksMsec() < deadline, "Room connection timed out.");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task TestNetworkMenu()
    {
        MenuRows.GetNode<Button>("Network").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForUi();

        var rows = _screen!.GetNode<Control>("Center/Panel/Rows");
        var internet = rows.GetNode<Button>("Modes/Online");
        var local = rows.GetNode<Button>("Modes/Local");
        var address = rows.GetNode<LineEdit>("AddressRow/Address");
        bool wasOnline = internet.ButtonPressed;
        var endpoint = rows.GetNode<LineEdit>("ServerRow/Endpoint");
        string original = endpoint.Text;

        local.EmitSignal(BaseButton.SignalName.Pressed);
        Check(rows.GetNode<Control>("List").Visible, "LAN list hidden.");
        address.Text = "127.0.0.1";

        internet.EmitSignal(BaseButton.SignalName.Pressed);
        Check(!rows.GetNode<Control>("List").Visible && rows.GetNode<Control>("Server").Visible, "Wrong room controls.");
        address.Text = "bad-code";
        address.EmitSignal(LineEdit.SignalName.TextSubmitted, address.Text);
        Check(_session!.Room == null && rows.GetNode<Label>("Status").Text.Length > 0, "Invalid code accepted.");

        address.Text = "wss://example.org/ws#abcde-fghjk";
        address.EmitSignal(LineEdit.SignalName.TextChanged, address.Text);
        Check(address.Text == "ABCDE-FGHJK" && rows.GetNode<Button>("Server").Text.Contains("example.org"),
            "The invitation did not select its own relay.");
        rows.GetNode<Button>("ServerRow/Default").EmitSignal(BaseButton.SignalName.Pressed);
        Check(endpoint.Text.Length == 0, "Default kept the manual endpoint.");
        endpoint.Text = original;

        local.EmitSignal(BaseButton.SignalName.Pressed);
        Check(address.Text == "127.0.0.1", "Lost the LAN address when switching tabs.");
        if (wasOnline)
            internet.EmitSignal(BaseButton.SignalName.Pressed);

        rows.GetNode<Button>("Back").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForUi();
        Check(_screen is MainMenu && _session == null, "Leaving the network menu kept a session alive.");
    }

    private MatchController StartTestBattle()
    {
        var menu = MenuRows;
        var seed = menu.GetNode<LineEdit>("Grid/Map/Seed");
        var start = menu.GetNode<Button>("Start");
        seed.Text = "2147483648";
        seed.EmitSignal(LineEdit.SignalName.TextChanged, seed.Text);
        seed.EmitSignal(LineEdit.SignalName.TextSubmitted, seed.Text);
        Check(start.Disabled && _screen is MainMenu, "Invalid map number started a random match.");

        var second = menu.GetNode("Grid/Bots").GetChild<Button>(1);
        second.ButtonPressed = true;
        second.EmitSignal(BaseButton.SignalName.Pressed);
        menu.GetNode<Button>("Grid/Map/Roll").EmitSignal(BaseButton.SignalName.Pressed);
        Check(!start.Disabled && int.TryParse(seed.Text, out int rolled) && rolled > 0, "Invalid dice roll.");

        seed.Text = "11";
        menu.GetNode<OptionButton>("Grid/Difficulty").Selected = Array.IndexOf(Difficulties.All, BotDifficulty.Hard);
        start.EmitSignal(BaseButton.SignalName.Pressed);

        var match = (MatchController)_screen!;
        Check(match.Config.BotCount == 2 && match.ActualSeed == 11, "Unexpected battle setup.");

        return match;
    }

    private async Task TestBattleControls(MatchController match)
    {
        await WaitForUi(1);
        var capital = match.Sim.GetFaction(match.LocalFactionId)!.CapitalId;
        match.Selection.SelectBuilding(capital);
        match.Camera.SetZoomIndex(0);
        await WaitForUi();

        // Switch between the overview batches and individual units.
        match.Selection.Select(match.Sim.Units.Where(u => u.FactionId == match.LocalFactionId).Select(u => u.Id), false);
        await WaitForUi();
        match.Selection.Clear();
        await WaitForUi();

        match.Camera.SetZoomIndex(3);
        match.Camera.CenterOn(Vector2.Zero);

        var corner = match.Camera.Position;
        GetViewport().PushInput(new InputEventKey { PhysicalKeycode = Key.Home, Pressed = true });
        Check(match.Camera.Position != corner, "Home did not bring the camera back.");
        await WaitForUi();

        match.SetPaused(true);

        var pause = match.GetNode<Control>("PauseMenu/Dim/Center/Panel/Rows");
        Check(pause.GetNode<Button>("Seed").Text.Contains("11"), "Missing map seed on pause.");

        pause.GetNode<Button>("Help").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForUi();

        var guide = match.GetNode<Control>("PauseMenu/HowToPlay/Center/Panel/Rows");
        var text = guide.GetNode<RichTextLabel>("Text");

        foreach (Button chapter in guide.GetNode<Container>("Chapters").GetChildren())
        {
            chapter.ButtonPressed = true;
            chapter.EmitSignal(BaseButton.SignalName.Pressed);
            Check(text.GetParsedText().Length > 100, $"Empty help chapter {chapter.Text}.");
        }

        GetViewport().PushInput(new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true });
        Check(match.IsPaused && pause.IsVisibleInTree(), "Closing the guide did not return to pause.");

        pause.GetNode<Button>("Restart").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForUi();
        Check(_screen is MatchController { ActualSeed: 11, IsPaused: false }, "Restart lost the original map.");
        ((MatchController)_screen!).RequestMenu();
        await WaitForUi();
    }

    private async Task TestSoloDefense()
    {
        var menu = MenuRows;
        menu.GetNode<Button>("Modes/Defense").ButtonPressed = true;
        Check(!menu.GetNode<Control>("Grid/Bots").Visible, "Defense still shows opponents.");

        var seed = menu.GetNode<LineEdit>("Grid/Map/Seed");
        seed.Text = "";
        seed.EmitSignal(LineEdit.SignalName.TextSubmitted, "");
        await WaitForUi(1);

        var match = (MatchController)_screen!;
        Check(match.Config.IsDefense && match.Bots.Count == 0 && match.Sim.Defense != null, "Invalid solo Defense match.");

        int original = match.ActualSeed;
        match.RequestRestart();
        await WaitForUi();

        var replay = (MatchController)_screen!;
        Check(replay.ActualSeed == original, "Retry rolled another random map.");
        replay.RequestMenu();
        await WaitForUi();

        menu = MenuRows;
        Check(menu.GetNode<Button>("Modes/Defense").ButtonPressed, "Defense mode was forgotten.");
        Check(menu.GetNode<LineEdit>("Grid/Map/Seed").Text == "", "Retry overwrote the random seed setting.");
        menu.GetNode<Button>("Modes/Battle").ButtonPressed = true;
        Check(menu.GetNode("Grid/Bots").GetChild<Button>(1).ButtonPressed, "Battle settings were lost.");
    }
}
