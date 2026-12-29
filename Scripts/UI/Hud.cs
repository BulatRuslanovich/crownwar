using System.Collections.Generic;
using Godot;
using Warcrown.Core;
using Warcrown.Interaction;
using Warcrown.Sim.Buildings;
using Warcrown.Sim.Core;

namespace Warcrown.UI;

/// <summary>
/// Player HUD: resources, the build bar, the selected building's panel and short messages.
/// Reads the simulation and only ever changes it by issuing commands. All text goes through the
/// translation tables (Translations/strings.csv).
/// </summary>
public partial class Hud : CanvasLayer
{
    private const float MessageDuration = 3f;

    /// <summary>Recruits ordered at once by a Shift+click.</summary>
    private const int ShiftRecruitCount = 5;

    private static readonly Color ProblemColor = UiPalette.Problem;
    private static readonly Color DefaultTextColor = UiPalette.Text;
    private static readonly Color NightColor = UiPalette.Night;

    /// <summary>Physical hotkey per building type id; types without one are still on the bar.</summary>
    private static readonly Dictionary<string, Key> BuildHotkeys = new()
    {
        ["mine"] = Key.M,
        ["barracks"] = Key.B,
        ["tower"] = Key.T,
        ["watchtower"] = Key.V,
        ["catapult"] = Key.C,
    };

    private readonly List<(Button Button, string UnitTypeId)> _recruitButtons = new();
    private Control _selectionPanel = null!;
    private Label _selectionTitle = null!;
    private Container _selectionTypes = null!;
    private ProgressBar _selectionHealth = null!;
    private readonly Dictionary<(string Id, bool Portrait), Texture2D> _unitIcons = new();

    private readonly List<(Button Button, BuildingType Type, Label Price, Label Details)> _buildButtons = new();
    private MatchController _match = null!;
    private BuildPlacement _placement = null!;
    private Label _gold = null!;
    private Label _income = null!;
    private Label _army = null!;
    private Label _dayNight = null!;
    private Button _demolishButton = null!;

    /// <summary>The first press arms the demolish button for a few seconds; a second press pulls the building down.</summary>
    private (int BuildingId, ulong UntilMs)? _demolishArmed;
    private const ulong DemolishConfirmMs = 3000;
    private Label _buildHint = null!;
    private Control _buildingPanel = null!;
    private Label _title = null!;
    private Label _info = null!;
    private ProgressBar _durability = null!;
    private readonly StyleBoxFlat _durabilityFill = new();

    /// <summary>The "i" by the title: what the building does, in its tooltip.</summary>
    private Control _about = null!;
    private Container _recruitRow = null!;
    private Label _queue = null!;
    private ProgressBar _progress = null!;
    private Label _upgradeTitle = null!;
    private Button _upgradeButton = null!;
    private ProgressBar _upgradeProgress = null!;
    private MessageFeed _messages = null!;
    private Scoreboard _scoreboard = null!;
    private AlertIndicator _alert = null!;
    private int? _panelBuildingId;
    private Button _diplomacyButton = null!;

    /// <summary>Bumped when the language changes, so every cached text is rebuilt.</summary>
    private int _textVersion;

    /// <summary>The colouring each button last got from <see cref="MarkAvailable"/>.</summary>
    private readonly Dictionary<Button, bool> _shownAvailable = new();

    /// <summary>Peace and war with the other players (P).</summary>
    public DiplomacyPanel Diplomacy { get; private set; } = null!;

    public void Initialize(MatchController match, BuildPlacement placement)
    {
        _match = match;
        _placement = placement;

        var actions = new Theme();
        var menu = GD.Load<Theme>("res://Assets/UI/menu_theme.tres");

        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" })
        {
            var style = (StyleBoxFlat)menu.GetStylebox(state, "Button").Duplicate();
            style.ContentMarginLeft = style.ContentMarginRight = 6;
            style.ContentMarginTop = style.ContentMarginBottom = 5;

            if (state is "pressed" or "hover_pressed")
                style.BorderColor = new Color("ffcd68");

            actions.SetStylebox(state, "Button", style);
        }

        foreach (string name in new[] { "BuildingPanel", "BuildBar", "SelectionPanel", "ResourceBar" })
            GetNode<Control>(name).Theme = actions;

        _gold = GetNode<Label>("ResourceBar/Row/Gold");
        _income = GetNode<Label>("ResourceBar/Row/Income");
        _income.MouseFilter = Control.MouseFilterEnum.Pass; // labels ignore the mouse by default: no tooltip
        _army = GetNode<Label>("ResourceBar/Row/Army");
        _buildHint = GetNode<Label>("BuildBar/Rows/Hint");
        _buildingPanel = GetNode<Control>("BuildingPanel");
        _title = GetNode<Label>("BuildingPanel/Rows/TitleRow/Title");
        _title.GetParent().AddChild(_buildingArt);
        _title.GetParent().MoveChild(_buildingArt, 0);
        _about = GetNode<Control>("BuildingPanel/Rows/TitleRow/About");
        _info = GetNode<Label>("BuildingPanel/Rows/Info");
        _durability = GetNode<ProgressBar>("BuildingPanel/Rows/Durability");
        _durability.AddThemeStyleboxOverride("fill", _durabilityFill);
        _durability.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color("050b13") });
        _recruitRow = GetNode<Container>("BuildingPanel/Rows/RecruitButtons");
        CreateDoctrineRow(GetNode("BuildingPanel/Rows"), _recruitRow);
        _toCastle = new Button { FocusMode = Control.FocusModeEnum.None, Visible = false };
        _toCastle.Icon = Icons.Glyph(Icons.Symbol.Flag);
        _toCastle.AddThemeFontSizeOverride("font_size", 14);
        _toCastle.Pressed += GoToCastle;
        GetNode("BuildingPanel/Rows").AddChild(_toCastle);
        _queue = GetNode<Label>("BuildingPanel/Rows/Queue");
        _progress = GetNode<ProgressBar>("BuildingPanel/Rows/Progress");
        _upgradeTitle = GetNode<Label>("BuildingPanel/Rows/UpgradeTitle");
        _upgradeButton = GetNode<Button>("BuildingPanel/Rows/UpgradeButton");
        _upgradeButton.Icon = Icons.Glyph(Icons.Symbol.Hammer);
        _upgradeButton.FocusMode = Control.FocusModeEnum.None;
        _upgradeButton.Pressed += UpgradeSelected;
        _upgradeProgress = GetNode<ProgressBar>("BuildingPanel/Rows/UpgradeProgress");
        _demolishButton = new Button { FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        _demolishButton.AddThemeFontSizeOverride("font_size", 14);
        _demolishButton.Pressed += DemolishSelected;
        GetNode("BuildingPanel/Rows").AddChild(_demolishButton);
        _dayNight = new Label { MouseFilter = Control.MouseFilterEnum.Pass };
        GetNode("ResourceBar/Row").AddChild(_dayNight);
        _messages = new MessageFeed { Name = "Messages" };
        AddChild(_messages);
        AddChild(_threats);
        _messages.Initialize(GetNode<Label>("Message"), MessageDuration);
        _alert = GetNode<AlertIndicator>("AlertIndicator");
        _alert.Initialize(match);
        _buildingPanel.Visible = false;
        CreateBuildButtons(GetNode<HBoxContainer>("BuildBar/Rows/Buttons"));
        AddResourceIcons();
        AddWaveCounter();
        GetNode<Minimap>("MinimapPanel/Minimap").Initialize(match);
        _scoreboard = new Scoreboard { Name = "Scoreboard" };
        AddChild(_scoreboard);
        _scoreboard.Initialize(match);
        Diplomacy = new DiplomacyPanel { Name = "Diplomacy" };
        AddChild(Diplomacy);
        Diplomacy.Initialize(match, this);

        // On the top bar only when there is someone to deal with: bots do not do diplomacy.
        _diplomacyButton = new Button { Text = "DIPLO_BUTTON", FocusMode = Control.FocusModeEnum.None, Visible = false };
        _diplomacyButton.AddThemeFontSizeOverride("font_size", 14);
        _diplomacyButton.Pressed += Diplomacy.Toggle;
        GetNode("ResourceBar/Row").AddChild(_diplomacyButton);
        CreateNetworkHud();
        _selectionPanel = GetNode<Control>("SelectionPanel");
        _selectionTitle = GetNode<Label>("SelectionPanel/Rows/Title");
        _selectionTypes = GetNode<Container>("SelectionPanel/Rows/Types");
        _selectionHealth = GetNode<ProgressBar>("SelectionPanel/Rows/Health");
        CreateTroopStats();
        _selectionPanel.Visible = false;
        FitBottomPanels();
        UiMotion.FitOverlay(GetNode<Control>("ResourceBar"), 1);
        UiMotion.FitOverlay(_messages);
        UpdateResourceBar(0f); // filled from the start, even if the match opens paused
    }

    // The doctrine chooser is wider than the ordinary castle panel. Keep all five building
    // buttons clickable between the current selection and the minimap, even at large UI scales.
    private void FitBottomPanels()
    {
        var bar = GetNode<Control>("BuildBar");
        var map = GetNode<Control>("MinimapPanel");

        void Fit()
        {
            const float gap = 8f;
            float width = GetViewport().GetVisibleRect().Size.X;
            float left = _buildingPanel.Visible ? _buildingPanel.Size.X : _selectionPanel.Visible ? _selectionPanel.Size.X : 0f;
            float scale = Mathf.Min(1f, (width - 4 * gap) / Mathf.Max(1248f, left + bar.Size.X + map.Size.X));

            void ScalePanel(Control panel, float anchor)
            {
                panel.PivotOffset = new Vector2(panel.Size.X * anchor, panel.Size.Y);
                panel.Scale = Vector2.One * scale;
            }

            ScalePanel(_buildingPanel, 0);
            ScalePanel(_selectionPanel, 0);
            ScalePanel(map, 1);
            ScalePanel(bar, 0.5f);

            float min = 2 * gap + (left + bar.Size.X / 2) * scale;
            float max = width - 2 * gap - (map.Size.X + bar.Size.X / 2) * scale;
            float centre = Mathf.Clamp(width / 2, min, Mathf.Max(min, max));
            bar.Position = new Vector2(Mathf.Round(centre - bar.Size.X / 2), bar.Position.Y);
        }

        foreach (var panel in new[] { _buildingPanel, _selectionPanel, bar, map })
            panel.Resized += Fit;

        _buildingPanel.VisibilityChanged += Fit;
        _selectionPanel.VisibilityChanged += Fit;
        GetViewport().SizeChanged += Fit;
        TreeExiting += () => GetViewport().SizeChanged -= Fit;
        Fit();
    }

    private Texture2D UnitIcon(string id, bool portrait = false)
    {
        if (_unitIcons.TryGetValue((id, portrait), out var icon))
            return icon;

        var color = FactionColors.Get(_match.LocalFactionId);
        icon = portrait ? Icons.Portrait(id, color) : Icons.Unit(id, color);
        _unitIcons[(id, portrait)] = icon;

        return icon;
    }

    public override void _ExitTree()
    {
        if (_match?.Net is { } net)
            net.Session.ChatReceived -= ReceiveChat;

        foreach (var icon in _unitIcons.Values)
            icon.Dispose();

        _unitIcons.Clear();
    }

    public override void _Process(double delta)
    {
        ExpireWarnings();
        UpdateResourceBar((float)delta);
        UpdateWaveCounter();
        UpdateBuildButtons();
        UpdateRest(delta);
    }

    /// <summary>The language changed: every text shown is built again.</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
            _textVersion++;
    }

    /// <summary>
    /// Whether what a part of the HUD shows has changed since it was last drawn (and remembers the new state).
    /// The HUD runs every frame; its texts are formatted, translated and handed to the engine only when this says so.
    /// </summary>
    private static bool Changed<T>(ref T shown, T now)
    {
        if (EqualityComparer<T>.Default.Equals(shown, now))
            return false;

        shown = now;
        return true;
    }

    private static readonly StringName[] TextColorSlots =
        { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" };
    private static readonly StringName[] IconColorSlots =
        { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color" };
    private static readonly Color DimmedIcon = new(1f, 1f, 1f, 0.55f);

    /// <summary>An unaffordable button keeps its picture (dimmed) and shows its price in red.</summary>
    private void MarkAvailable(Button button, bool available)
    {
        if (_shownAvailable.TryGetValue(button, out bool shown) && shown == available)
            return;

        _shownAvailable[button] = available;

        var text = available ? DefaultTextColor : ProblemColor;

        foreach (var slot in TextColorSlots)
            button.AddThemeColorOverride(slot, text);

        var icon = available ? Colors.White : DimmedIcon;

        foreach (var slot in IconColorSlots)
            button.AddThemeColorOverride(slot, icon);
    }

    private void UpdateRest(double delta)
    {
        // Only while placing, and only to say why it cannot go here.
        // Nobody near is no obstacle while someone can walk over to build.
        bool blocked = _placement.ActiveType != null && _placement.CurrentError != BuildError.None && _placement.Builder == null;
        _buildHint.Visible = blocked;

        if (blocked)
            _buildHint.Text = HudText.DescribePlacement(_placement.CurrentError);

        UpdateSelectionPanel();
        UpdateBuildingPanel();
        _diplomacyButton.Visible = Diplomacy.HasCounterparts;

        UpdateNetworkHud(delta);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: false } key)
            return;

        if (key.PhysicalKeycode == Key.P)
        {
            Diplomacy.Toggle();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.PhysicalKeycode == Key.U)
        {
            UpgradeSelected();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.PhysicalKeycode == Key.Delete)
        {
            DemolishSelected();
            GetViewport().SetInputAsHandled();
            return;
        }

        foreach (var (_, type, _, _) in _buildButtons)
        {
            if (BuildHotkeys.TryGetValue(type.Id, out var hotkey) && key.PhysicalKeycode == hotkey)
            {
                _placement.Begin(type.Id);
                GetViewport().SetInputAsHandled();
                return;
            }
        }
    }
}
