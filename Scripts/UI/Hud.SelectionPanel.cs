using System.Linq;
using Godot;

namespace Warcrown.UI;

/// <summary>The selected troops: how many of each kind, how many veterans and how healthy they are.</summary>
public partial class Hud
{
    private (int Tick, int Selection, int Text) _selectionState = (-1, -1, -1);
    private (int Selection, int Count, int Rank, int Text) _compositionState = (-1, -1, -1, -1);
    private (int Count, int Veterans, int Text) _titleState = (-1, -1, -1);
    private readonly Label _troopHealth = new();
    private readonly Label _experience = new();
    private readonly HBoxContainer _medal = new();
    private readonly ProgressBar _rankProgress = new() { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 7) };
    private (int Id, int Health, int Max, int XP, int Text) _lastStats;

    private void CreateTroopStats()
    {
        _selectionTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var stats = new HBoxContainer();
        _selectionHealth.GetParent().AddChild(stats);
        stats.AddThemeConstantOverride("separation", 8);
        stats.AddChild(new TextureRect { Texture = Icons.Glyph(Icons.Symbol.Heart), StretchMode = TextureRect.StretchModeEnum.KeepCentered });
        stats.AddChild(_troopHealth);
        stats.AddChild(_medal);
        _medal.AddChild(new TextureRect { Texture = Icons.Glyph(Icons.Symbol.Medal), StretchMode = TextureRect.StretchModeEnum.KeepCentered });
        _medal.AddChild(_experience);
        _experience.AddThemeColorOverride("font_color", new Color("efca84"));
        _rankProgress.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color("d6a24e") });
        _selectionHealth.GetParent().AddChild(_rankProgress);
    }

    private void UpdateTroopStats(Sim.Units.Unit? single, int health, int max)
    {
        if (!Changed(ref _lastStats, (single?.Id ?? -1, health, max, single?.Experience ?? 0, _textVersion)))
            return;

        _troopHealth.Text = $"{health}/{max}";

        var ranks = _match.Sim.Rules.Veterancy.Ranks;
        _medal.Visible = single != null && ranks.Count > 0;
        _rankProgress.Visible = single != null && single.Rank < ranks.Count;

        if (single == null || ranks.Count == 0)
            return;

        string rank = single.Rank > 0 ? Tr(HudText.RankKey(single.Rank)).TrimEnd('!') + "  " : "";
        _experience.Text = rank + string.Format(Tr("HUD_XP"), single.Experience);

        if (_rankProgress.Visible)
        {
            int next = ranks[single.Rank].Experience;
            _experience.Text += $"/{next}";
            _rankProgress.MinValue = 0;
            _rankProgress.MaxValue = next;
            _rankProgress.MinValue = single.Rank == 0 ? 0 : ranks[single.Rank - 1].Experience;
            _rankProgress.Value = single.Experience;
        }
    }

    /// <summary>
    /// Selected troops: how many of each type (a click keeps only that type) and how healthy they are.
    /// Hidden while a building is selected, whose panel takes the same place.
    /// </summary>
    private void UpdateSelectionPanel()
    {
        int selection = _match.Selection.Version;
        if (!Changed(ref _selectionState, (_match.Sim.Tick, selection, _textVersion)))
            return;

        int count = 0, veterans = 0, health = 0, maxHealth = 0;
        Sim.Units.Unit? last = null;

        foreach (int id in _match.Selection.Ids)
        {
            if (_match.Sim.GetUnit(id) is not { } unit)
                continue;

            count++;
            last = unit;

            if (unit.Rank > 0)
                veterans++;

            health += unit.Health;
            maxHealth += unit.MaxHealth;
        }

        _selectionPanel.Visible = count > 0 && _match.Selection.BuildingId == null;

        if (!_selectionPanel.Visible)
            return;

        _selectionHealth.Value = 100.0 * health / System.Math.Max(1, maxHealth);
        UpdateTroopStats(count == 1 ? last : null, health, maxHealth);

        if (Changed(ref _titleState, (count, veterans, _textVersion)))
        {
            _selectionTitle.Text = veterans > 0 && count > 1
                ? string.Format(Tr("HUD_SELECTED_VETERANS"), count, veterans)
                : string.Format(Tr("HUD_SELECTED"), count);
        }

        // A veteran can gain another rank without changing the number of veterans.
        int rank = count == 1 ? last!.Rank : 0;
        if (!Changed(ref _compositionState, (selection, count, rank, _textVersion)))
            return;

        var groups = _match.Selection.Ids
            .Select(id => _match.Sim.GetUnit(id))
            .OfType<Sim.Units.Unit>()
            .GroupBy(unit => unit.Type.Id)
            .OrderBy(group => group.Key)
            .Select(group => (group.First().Type, Count: group.Count()))
            .ToList();

        foreach (var child in _selectionTypes.GetChildren())
            child.QueueFree();

        foreach (var (type, ofType) in groups)
        {
            string id = type.Id;
            var button = new Button
            {
                Text = groups.Count == 1 ? Names.Of(type) + $"  ×{ofType}" : $"×{ofType}",
                Icon = UnitIcon(id, portrait: true),
                FocusMode = Control.FocusModeEnum.None,
                TooltipText = HudText.DescribeUnitType(_match.Sim, type, recruiting: false) + "\n" + Tr("HUD_SELECT_ONLY_TYPE"),
            };
            button.Pressed += () => _match.Selection.Select(
                _match.Selection.Ids.Where(uid => _match.Sim.GetUnit(uid)?.Type.Id == id).ToList(), additive: false);
            _selectionTypes.AddChild(button);

            if (count == 1)
            {
                var stats = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                _selectionTypes.AddChild(stats);

                float bonus = rank == 0 ? 1f : _match.Sim.Rules.Veterancy.Ranks[rank - 1].DamageFactor;
                int damage = type.IsSiege ? Mathf.RoundToInt(type.Damage * type.BuildingDamageMultiplier) : type.Damage;
                AddStat(stats, type.IsHealer ? Icons.Symbol.Heal : Icons.Symbol.Sword,
                    type.Heal?.Amount ?? Mathf.RoundToInt(damage * bonus), "HUD_POWER");
                AddStat(stats, Icons.Symbol.Boot, type.Speed, "HUD_SPEED");
            }
        }
    }

    private static void AddStat(HBoxContainer row, Icons.Symbol symbol, float value, string tooltip)
    {
        row.AddChild(new TextureRect
        {
            Texture = Icons.Glyph(symbol),
            StretchMode = TextureRect.StretchModeEnum.KeepCentered,
            TooltipText = tooltip,
            MouseFilter = Control.MouseFilterEnum.Pass,
        });
        row.AddChild(new Label { Text = $"{value:0.#}  ", TooltipText = tooltip, MouseFilter = Control.MouseFilterEnum.Pass });
    }
}
