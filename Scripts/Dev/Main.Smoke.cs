using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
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
