using System.Collections.Generic;
using Godot;
using Warcrown.Sim.Buildings;
using Warcrown.Sim.Core;
using Warcrown.Sim.Units;

namespace Warcrown.UI;

/// <summary>
/// The doctrine row of the castle's panel: a button per doctrine until the player commits to one (it opens at the
/// rules' number of barracks), then the name of the chosen one.
/// </summary>
public partial class Hud
{
    private VBoxContainer _doctrineRow = null!;
    private Label _doctrineTitle = null!;
    private sealed record DoctrineCard(Button Button, Doctrine Doctrine, VBoxContainer Content, Label Name, Label[] Stats);
    private readonly List<DoctrineCard> _doctrineButtons = new();
    private (string? Chosen, int Level, int Text) _doctrineShown = ("?", -1, -1);

    private void CreateDoctrineRow(Node rows, Node after)
    {
        _doctrineRow = new VBoxContainer();
        _doctrineTitle = new Label();
        _doctrineTitle.AddThemeFontSizeOverride("font_size", 14);
        _doctrineTitle.AddThemeColorOverride("font_color", new Color("f3d9a8"));
        _doctrineRow.AddChild(_doctrineTitle);

        var buttons = new HBoxContainer();
        _doctrineRow.AddChild(buttons);

        foreach (var doctrine in _match.Sim.Rules.Doctrines)
        {
            var button = new Button { FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            string id = doctrine.Id;
            var content = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            button.AddChild(content);
            content.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            content.OffsetTop = 6;
            content.AddThemeConstantOverride("separation", 1);

            var heading = new HBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            content.AddChild(heading);
            var (symbol, tint) = id switch
            {
                "raid" => (Icons.Symbol.Sword, new Color("ffbf8e")),
                "fortress" => (Icons.Symbol.Shield, new Color("a3d8ff")),
                _ => (Icons.Symbol.Medal, new Color("ffda78")),
            };
            heading.AddChild(new TextureRect
            {
                Texture = Icons.Glyph(symbol),
                StretchMode = TextureRect.StretchModeEnum.KeepCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });

            var name = new Label();
            name.AddThemeColorOverride("font_color", tint);
            heading.AddChild(name);

            var stats = new Label[3];

            for (int i = 0; i < stats.Length; i++)
            {
                stats[i] = new Label { HorizontalAlignment = HorizontalAlignment.Center };
                stats[i].AddThemeFontSizeOverride("font_size", 13);
                content.AddChild(stats[i]);
            }

            button.Pressed += () => _match.Issue(new ChooseDoctrineCommand(_match.LocalFactionId, id));
            buttons.AddChild(button);
            _doctrineButtons.Add(new DoctrineCard(button, doctrine, content, name, stats));
        }

        rows.AddChild(_doctrineRow);
        rows.MoveChild(_doctrineRow, after.GetIndex() + 1);
        _doctrineRow.Visible = false;
    }

    private void UpdateDoctrine(Building building, bool own)
    {
        var sim = _match.Sim;
        _doctrineRow.Visible = own && building.IsComplete && building.Type.Recruits.Count > 0 && sim.Rules.Doctrines.Count > 0
                               && sim.GetFaction(_match.LocalFactionId) != null;

        if (!_doctrineRow.Visible)
            return;

        string? chosen = sim.GetFaction(_match.LocalFactionId)!.Doctrine;
        int level = sim.UnlockLevel(_match.LocalFactionId);
        if (!Changed(ref _doctrineShown, (chosen, level, _textVersion)))
            return;

        if (sim.Rules.FindDoctrine(chosen) is { } doctrine)
        {
            _doctrineTitle.Text = string.Format(Tr("HUD_DOCTRINE_CHOSEN"), Tr(HudText.DoctrineKey(doctrine)));
            _doctrineTitle.TooltipText = HudText.DescribeDoctrine(sim, doctrine);
            _doctrineTitle.MouseFilter = Control.MouseFilterEnum.Pass;

            foreach (var card in _doctrineButtons)
                card.Button.Visible = false;

            return;
        }

        _doctrineTitle.Text = level < sim.Rules.DoctrineBarracks
            ? string.Format(Tr("HUD_DOCTRINE_LOCKED"), level, sim.Rules.DoctrineBarracks)
            : Tr("HUD_DOCTRINE_CHOOSE");
        _doctrineTitle.TooltipText = "";
        foreach (var (button, option, content, name, stats) in _doctrineButtons)
        {
            var error = sim.CanChooseDoctrine(_match.LocalFactionId, option.Id);
            button.Visible = true;
            name.Text = Tr(HudText.DoctrineKey(option));

            bool open = error == DoctrineError.None;
            content.Modulate = open ? Colors.White : new Color("b5bccc");

            void Stat(int index, string key, float value, bool lowerIsBetter = false)
            {
                var label = stats[index];
                label.Visible = open;
                label.Text = string.Format(Tr(key), value);
                label.AddThemeColorOverride("font_color", (value < 0) == lowerIsBetter ? UiPalette.Friendly : new Color("ffa795"));
            }

            if (option.FortIncome > 0)
            {
                Stat(0, "DOCTRINE_BUILD", (option.ConstructionSpeed - 1f) * 100f);
                Stat(1, "DOCTRINE_UPKEEP", (option.UpkeepFactor - 1f) * 100f, true);
                Stat(2, "DOCTRINE_FORT", option.FortIncome);
            }
            else
            {
                Stat(0, "DOCTRINE_SPEED", (option.SpeedFactor - 1f) * 100f);
                Stat(1, "DOCTRINE_HEALTH", (option.HealthFactor - 1f) * 100f);
                Stat(2, "DOCTRINE_COST", (option.CostFactor - 1f) * 100f, true);
            }

            button.CustomMinimumSize = content.GetCombinedMinimumSize() + new Vector2(16, 12);

            string about = HudText.DescribeDoctrine(sim, option);
            button.AccessibilityName = name.Text;
            button.TooltipText = open ? about : HudText.Describe(error, sim.Rules.DoctrineBarracks) + "\n" + about;
        }
    }
}
