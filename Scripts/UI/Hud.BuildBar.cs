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
            int pending = _match.Net?.PendingBuilds(type.Id) ?? 0;
            int cost = _match.Sim.BuildCost(type, _match.LocalFactionId, pending);
            bool available = faction.Treasury.Gold - (_match.Net?.ReservedGold ?? 0) >= cost
                && (type.MaxCount == 0 || standing + pending < type.MaxCount);
            bool pressed = _placement.ActiveType == type;
            bool shown = type.IsBuildable || _match.Sim.MayBuildOutpost(_match.LocalFactionId, type);
            if (!Changed(ref _buildShown[i], (standing, cost, available, pressed, shown, _textVersion)))
                continue;

            button.Visible = shown;

            if (!shown && pressed)
                _placement.Cancel();

            price.Text = cost.ToString();
            details.Text = BuildDetails(type, standing);
            price.AddThemeColorOverride("font_color", available ? new Color("f1cc82") : ProblemColor);
            button.AccessibilityName = $"{Names.Of(type)} {price.Text} {Tr("HUD_GOLD_SHORT")} {details.Text}";
            MarkAvailable(button, available);
            button.ButtonPressed = pressed;
        }
    }

    private void CreateBuildButtons(HBoxContainer row)
    {
        bool defense = _match.Sim.Defense != null;
        var coin = Icons.Coin(1);

        foreach (var type in _match.Sim.Rules.BuildingTypes.Where(t => t.IsBuildable || defense && t.IsCapital).OrderBy(t => _match.Sim.BuildCost(t, _match.LocalFactionId)))
        {
            var button = new Button
            {
                CustomMinimumSize = new Vector2(101, 54),
                Icon = Icons.BuildingCard(type.Id, FactionColors.Get(_match.LocalFactionId)),
                IconAlignment = HorizontalAlignment.Left,
                ToggleMode = true,
                FocusMode = Control.FocusModeEnum.None,
                TooltipText = type.IsCapital
                    ? Tr("DEFENSE_OUTPOST") + "\n" + Tr("DEFENSE_OUTPOST_TOOLTIP")
                    : Names.Of(type) + "\n" + HudText.DescribeBuildingType(_match.Sim, type)
                      + (type.MaxCount > 0 ? "\n" + string.Format(Tr("INFO_LIMIT"), type.MaxCount) : ""),
                Visible = type.IsBuildable,
            };
            var column = new VBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            button.AddChild(column);
            column.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            column.OffsetLeft = 41;
            column.OffsetRight = -3;
            column.AddThemeConstantOverride("separation", 0);

            var price = new Label { HorizontalAlignment = HorizontalAlignment.Center };
            var details = new Label { HorizontalAlignment = HorizontalAlignment.Center };
            price.AddThemeFontSizeOverride("font_size", 14);
            details.AddThemeFontSizeOverride("font_size", 12);
            details.AddThemeColorOverride("font_color", new Color("d4deed"));

            var costRow = new HBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            costRow.AddThemeConstantOverride("separation", 3);
            costRow.AddChild(new TextureRect
            {
                Texture = coin,
                StretchMode = TextureRect.StretchModeEnum.KeepCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            costRow.AddChild(price);
            column.AddChild(costRow);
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
