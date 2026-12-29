using System;
using System.Globalization;
using Godot;
using Warcrown.Core;
using Warcrown.Sim.Core;

namespace Warcrown.UI;

/// <summary>Single-player setup and access to the network game, settings and field guide.</summary>
public partial class MainMenu : Control
{
    private Control _menuPanel = null!;
    private Control[] _battleOptions = null!;
    private Button _battle = null!;
    private Button _defense = null!;
    private Label _defenseHint = null!;
    private Button _start = null!;
    private OptionButton _difficulty = null!;
    private LineEdit _seed = null!;
    private HowToPlay _help = null!;

    internal SinglePlayerSetup Setup { get; set; } = new();
    internal event Action<SinglePlayerSetup>? StartRequested;
    public event Action? NetworkRequested;
    public event Action? QuitRequested;

    public override void _Ready()
    {
        _menuPanel = GetNode<Control>("Center");
        var rows = _menuPanel.GetNode<VBoxContainer>("Panel/Rows");
        var grid = rows.GetNode<GridContainer>("Grid");
        _battle = WithIcon(rows, "Modes/Battle", Icons.Symbol.Sword);
        _defense = WithIcon(rows, "Modes/Defense", Icons.Symbol.Shield);
        _defenseHint = rows.GetNode<Label>("DefenseHint");
        _start = rows.GetNode<Button>("Start");
        _start.Pressed += Start;

        ConfigureBattle(grid);
        ConfigureSeed(grid);
        ConfigureNavigation(rows);

        _defense.ButtonPressed = Setup.Mode == MatchMode.Defense;
        _defense.Toggled += _ => UpdateMode();
        UpdateMode();

        GetNode<Label>("Version").Text = "v" + Net.GameVersion.Number;
        _start.GrabFocus();
    }

    private void ConfigureBattle(GridContainer grid)
    {
        var opponents = grid.GetNode<HBoxContainer>("Bots");
        _difficulty = grid.GetNode<OptionButton>("Difficulty");
        _battleOptions = new Control[]
        {
            grid.GetNode<Label>("BotsLabel"), opponents,
            grid.GetNode<Label>("DifficultyLabel"), _difficulty,
        };

        foreach (var difficulty in Difficulties.All)
            _difficulty.AddItem(Difficulties.MenuKey(difficulty));

        _difficulty.Selected = Math.Max(0, Array.IndexOf(Difficulties.All, Setup.Difficulty));

        var group = new ButtonGroup();
        var shield = _defense.Icon;

        for (int i = 1; i <= 3; i++)
        {
            int count = i;
            var button = new Button
            {
                Text = count.ToString(CultureInfo.InvariantCulture),
                Icon = shield,
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = Setup.Opponents == count,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                AccessibilityName = $"{Tr("MENU_OPPONENTS")} {count}",
            };

            button.AddThemeColorOverride("icon_normal_color", new Color("98928a"));
            button.AddThemeColorOverride("font_pressed_color", new Color("ffe6a3"));
            button.Pressed += () => Setup = Setup with { Opponents = count };
            opponents.AddChild(button);
        }
    }

    private void ConfigureSeed(GridContainer grid)
    {
        _seed = grid.GetNode<LineEdit>("Map/Seed");
        _seed.Text = Setup.Seed?.ToString(CultureInfo.InvariantCulture) ?? "";
        _seed.TextChanged += _ => ValidateSeed();
        _seed.TextSubmitted += _ => Start();

        var roll = WithIcon(grid, "Map/Roll", Icons.Symbol.Dice);
        roll.IconAlignment = HorizontalAlignment.Center;
        roll.AccessibilityName = Tr("MENU_ROLL");
        roll.Pressed += () =>
        {
            _seed.Text = GD.RandRange(1, 999999).ToString(CultureInfo.InvariantCulture);
            ValidateSeed();
            UiMotion.Pulse(roll, 1.08f);
        };
    }

    private void ConfigureNavigation(Control rows)
    {
        _help = GetNode<HowToPlay>("HowToPlay");
        var settings = GetNode<SettingsPanel>("Settings");
        settings.Visible = false;

        var help = WithIcon(rows, "Utilities/Help", Icons.Symbol.Book);
        help.Pressed += ShowHelp;
        _help.Closed += () => ReturnToMenu(help);

        var options = WithIcon(rows, "Utilities/Settings", Icons.Symbol.Gear);
        options.Pressed += () =>
        {
            _menuPanel.Visible = false;
            settings.Visible = true;
        };
        settings.Closed += () => ReturnToMenu(options);

        WithIcon(rows, "Network", Icons.Symbol.Flag).Pressed += () => NetworkRequested?.Invoke();
        rows.GetNode<Button>("Quit").Pressed += () => QuitRequested?.Invoke();
    }

    private static Button WithIcon(Control parent, string path, Icons.Symbol symbol)
    {
        var button = parent.GetNode<Button>(path);
        button.Icon = Icons.Glyph(symbol);
        button.IconAlignment = HorizontalAlignment.Left;
        button.AddThemeConstantOverride("h_separation", 10);

        return button;
    }

    public void ShowHelp()
    {
        _menuPanel.Visible = false;
        _help.Visible = true;
    }

    private void ReturnToMenu(Button button)
    {
        _menuPanel.Visible = true;
        button.GrabFocus();
    }

    private void UpdateMode()
    {
        bool defense = _defense.ButtonPressed;
        foreach (var option in _battleOptions)
            option.Visible = !defense;

        _defenseHint.Visible = defense;
        _start.Icon = defense ? _defense.Icon : _battle.Icon;
        _start.TooltipText = defense ? "MENU_DEFENSE_HINT" : "MENU_SUBTITLE";
        ValidateSeed();
    }

    private bool ValidateSeed()
    {
        bool random = string.IsNullOrWhiteSpace(_seed.Text);
        bool parsed = int.TryParse(_seed.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed);
        bool valid = random || parsed;

        _seed.Modulate = valid ? Colors.White : UiPalette.Problem;
        _seed.TooltipText = valid ? "" : "MENU_SEED_HINT";
        _start.Disabled = !valid;
        _start.Text = !valid ? "MENU_SEED_ERROR" : _defense.ButtonPressed ? "MENU_DEFEND" : "MENU_BATTLE";

        if (valid)
            Setup = Setup with { Seed = random ? null : seed };

        return valid;
    }

    private void Start()
    {
        if (!ValidateSeed())
            return;

        StartRequested?.Invoke(Setup with
        {
            Difficulty = Difficulties.All[_difficulty.Selected],
            Mode = _defense.ButtonPressed ? MatchMode.Defense : MatchMode.Versus,
        });
    }
}
