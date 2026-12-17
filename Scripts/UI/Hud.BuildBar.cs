using System.Linq;
using Godot;
using Warcrown.Core;
using Warcrown.Sim.Buildings;

namespace Warcrown.UI;

/// <summary>
/// The build bar: a button per building kind, with its price, hotkey and how many stand. In Defense a player whose
/// outpost has fallen also gets a button to build a new one.
/// </summary>
public partial class Hud
{
    /// <summary>
    /// The hotkey and how many of a limited kind stand already.
    /// The name and the rest are in the tooltip.
    /// </summary>
    private static string BuildDetails(BuildingType type, int standing)
    {
        string hotkey = BuildHotkeys.TryGetValue(type.Id, out var key) ? $"[{key}]" : "";
        string count = type.MaxCount > 0 ? $"{standing}/{type.MaxCount}" : "";
        return hotkey.Length > 0 && count.Length > 0 ? hotkey + " " + count : hotkey + count;
    }

    /// <summary>What each build button last showed: how many stand, the price (barracks grow dearer), whether it is
    /// affordable, pressed, in which language.</summary>
    private (int Standing, int Cost, bool Available, bool Pressed, bool Shown, int Text)[] _buildShown = System.Array.Empty<(int, int, bool, bool, bool, int)>();

    private void UpdateBuildButtons()
    {
        if (_match.Sim.GetFaction(_match.LocalFactionId) is not { } faction)
            return;
        if (_buildShown.Length != _buildButtons.Count)
        {
            _buildShown = new (int, int, bool, bool, bool, int)[_buildButtons.Count];
            System.Array.Fill(_buildShown, (-1, -1, false, false, false, -1));
        }
        for (int i = 0; i < _buildButtons.Count; i++)
        {
            var (button, type, price, details) = _buildButtons[i];
            int standing = type.MaxCount > 0 ? _match.Sim.CountBuildings(_match.LocalFactionId, type.Id) : 0;
            int cost = _match.Sim.BuildCost(type, _match.LocalFactionId);
            bool available = faction.Treasury.CanAfford(cost) && (type.MaxCount == 0 || standing < type.MaxCount);
            bool pressed = _placement.ActiveType == type;
            bool shown = type.IsBuildable || _match.Sim.MayBuildOutpost(_match.LocalFactionId, type);
            if (!Changed(ref _buildShown[i], (standing, cost, available, pressed, shown, _textVersion)))
                continue;
            button.Visible = shown;
            if (!shown && pressed)
                _placement.Cancel();
            price.Text = $"{cost}{Tr("HUD_GOLD_SHORT")}";
            details.Text = BuildDetails(type, standing);
            price.AddThemeColorOverride("font_color", available ? new Color("f1cc82") : ProblemColor);
            button.AccessibilityName = $"{Names.Of(type)} {price.Text} {details.Text}";
            MarkAvailable(button, available);
            button.ButtonPressed = pressed;
        }
    }

    private void CreateBuildButtons(HBoxContainer row)
    {
        bool defense = _match.Sim.Defense != null;
        var iron = (StyleBoxTexture)row.GetThemeStylebox("normal", "Button").Duplicate();
        iron.ModulateColor = new Color("a3a6ac");
        foreach (var type in _match.Sim.Rules.BuildingTypes.Where(t => t.IsBuildable || defense && t.IsCapital).OrderBy(t => _match.Sim.BuildCost(t, _match.LocalFactionId)))
        {
            var button = new Button
            {
                CustomMinimumSize = new Vector2(96, 54),
                Icon = Icons.Building(type.Id, FactionColors.Get(_match.LocalFactionId)),
                IconAlignment = HorizontalAlignment.Left,
                ToggleMode = true,
                FocusMode = Control.FocusModeEnum.None,
                TooltipText = type.IsCapital
                    ? Tr("DEFENSE_OUTPOST") + "\n" + Tr("DEFENSE_OUTPOST_TOOLTIP")
                    : Names.Of(type) + "\n" + HudText.DescribeBuildingType(_match.Sim, type)
                      + (type.MaxCount > 0 ? "\n" + string.Format(Tr("INFO_LIMIT"), type.MaxCount) : ""),
                Visible = type.IsBuildable,
            };
            // Compact: tall buildings are drawn narrower so every button stays about as high as the text.
            button.AddThemeConstantOverride("icon_max_width", 22);
            button.AddThemeStyleboxOverride("normal", iron);
            var column = new VBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            button.AddChild(column);
            column.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            column.OffsetLeft = 36;
            column.OffsetRight = -6;
            column.AddThemeConstantOverride("separation", 0);
            var price = new Label { HorizontalAlignment = HorizontalAlignment.Center };
            var details = new Label { HorizontalAlignment = HorizontalAlignment.Center };
            price.AddThemeFontSizeOverride("font_size", 14);
            details.AddThemeFontSizeOverride("font_size", 11);
            details.AddThemeColorOverride("font_color", new Color("ccc6b9"));
            column.AddChild(price);
            column.AddChild(details);
            string id = type.Id;
            button.Pressed += () =>
            {
                if (_placement.ActiveType?.Id == id)
                    _placement.Cancel();
                else
                    _placement.Begin(id);
            };
            row.AddChild(button);
            _buildButtons.Add((button, type, price, details));
        }
    }
}
