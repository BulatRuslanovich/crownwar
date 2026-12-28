using System.Collections.Generic;
using System.Linq;
using Godot;
using Warcrown.Core;
using Warcrown.Sim.Buildings;
using Warcrown.Sim.Core;

namespace Warcrown.UI;

/// <summary>The selected building's panel: health, recruiting, its training queue, upgrades and demolition.</summary>
public partial class Hud
{
    private readonly TextureRect _buildingArt = new()
    {
        CustomMinimumSize = new Vector2(44, 48),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };
    private (string Sprite, int Owner)? _illustrated;

    private void UpdateBuildingPanel()
    {
        UpdateSelectionPanel();
        var building = _match.Selection.BuildingId is { } id ? _match.Sim.GetBuilding(id) : null;
        _buildingPanel.Visible = building != null;
        if (building == null)
        {
            _panelBuildingId = null;
            return;
        }
        if (_panelBuildingId != building.Id)
        {
            _panelBuildingId = building.Id;
            RebuildRecruitButtons(building);
        }

        bool own = building.FactionId == _match.LocalFactionId;
        var sprite = World.Sprites.BuildingName(building.Type);
        if (_illustrated != (sprite, building.FactionId))
        {
            _buildingArt.Texture = Icons.Building(sprite, FactionColors.Get(building.FactionId));
            _illustrated = (sprite, building.FactionId);
        }
        UpdateBuildingInfo(building, own);
        UpdateRecruitButtons(building, own);
        UpdateDoctrine(building, own);
        UpdateBarracks(building, own);
        UpdateUpgrade(building, own);
        UpdateDemolish(building, own);
        UpdateQueue(building, own);
    }

    private Button _toCastle = null!;
    private (int Level, string? Doctrine, int Text)? _barracksShown;

    private void GoToCastle()
    {
        if (_match.Sim.GetFaction(_match.LocalFactionId) is not { } player ||
            _match.Sim.GetBuilding(player.CapitalId) is not { } castle)
            return;
        _placement.Cancel();
        _match.Selection.SelectBuilding(castle.Id);
        _match.Camera.CenterOn(SimConvert.ToWorld(castle.Position));
    }

    private void UpdateBarracks(Building building, bool own)
    {
        var sim = _match.Sim;
        var player = sim.GetFaction(_match.LocalFactionId);
        _toCastle.Visible = own && building.Type.UnlocksUnits && player != null && sim.GetBuilding(player.CapitalId) != null;
        if (!_toCastle.Visible || player == null)
            return;
        int level = sim.UnlockLevel(player.Id);
        if (!Changed(ref _barracksShown, (level, player.Doctrine, _textVersion)))
            return;
        _toCastle.Text = Tr("HUD_TRAIN_AT_CASTLE");
        _toCastle.TooltipText = "";
        var next = sim.Rules.Units.All
            .Where(type => type.BarracksRequired > level &&
                (type.Doctrine == null || player.Doctrine == null || type.Doctrine == player.Doctrine))
            .GroupBy(type => type.BarracksRequired).OrderBy(group => group.Key).FirstOrDefault();
        if (next == null)
            return;
        _toCastle.Text += "\n" + string.Format(Tr("HUD_NEXT_UNLOCK"), next.Key, string.Join(" / ", next.Select(Names.Of)));
        foreach (var type in next)
            if (player.Doctrine == null && sim.Rules.FindDoctrine(type.Doctrine) is { } doctrine)
                _toCastle.TooltipText += $"{Tr(HudText.DoctrineKey(doctrine))} · {Names.Of(type)}\n";
    }

    private (int Id, int Health, int Tier, int Built, int Slots, int Reserve, int Regen, int Text, int Night) _infoShown;

    /// <summary>
    /// The title (kind, level, owner) and the building's state: its health, how far it is built, and for a mine what it
    /// brings in and what is left. What the building does sits in the tooltip of the "i" by the title, not in the panel.
    /// </summary>
    private void UpdateBuildingInfo(Building building, bool own)
    {
        int built = building.IsComplete ? 101 : (int)(building.ConstructionProgress * 100f);
        int slots = building.Type.Recruits.Count > 0 ? _match.Sim.TrainingSlots(building) : 0;
        // 0 by day, 1/2 for unlit/lit at night, 3/4 for the preview just before dusk.
        bool dusk = !_match.Sim.IsNight && _match.Sim.SecondsToDayNightChange is > 0 and <= 30;
        int night = !building.IsComplete || building.Type.Attack == null || !(_match.Sim.IsNight || dusk)
            ? 0 : (_match.Sim.IsLit(building) ? 2 : 1) + (dusk ? 2 : 0);
        if (!Changed(ref _infoShown, (building.Id, building.Health, building.Type.Tier, built, slots, building.Deposit?.Reserve ?? 0,
                building.Deposit?.RegenTicksLeft / Simulation.TicksPerSecond ?? 0, _textVersion, night)))
            return;
        string level = building.Type.MaxTier > 1 ? " " + string.Format(Tr("HUD_TIER"), building.Type.Tier) : "";
        // Own buildings need no owner in the title (and the short title keeps the panel clear of the build bar).
        _title.Text = $"{Names.Of(building.Type)}{level}" + (own ? "" : $" ({Names.Faction(building.FactionId)})");
        string info = string.Format(Tr("HUD_HEALTH"), building.Health, building.MaxHealth);
        float fraction = building.Health / (float)building.MaxHealth;
        _durability.Value = 100.0 * fraction;
        _durabilityFill.BgColor = UiPalette.Health(fraction);
        if (!building.IsComplete)
            info += "\n" + string.Format(Tr("HUD_UNDER_CONSTRUCTION"), building.ConstructionProgress * 100f);
        else if (building.Deposit is { } deposit)
            info += "\n" + HudText.DescribeDeposit(deposit, building.Type.YieldBonus);
        if (night >= 3)
            info += "\n" + string.Format(Tr("HUD_DUSK_RANGE"), building.Type.Attack!.Range * (night == 4 ? 1f : _match.Sim.Rules.NightTowerRangeFactor));
        else if (night > 0)
            info += "\n" + (night == 2 ? Tr("HUD_NIGHT_LIT") : string.Format(Tr("HUD_NIGHT_DARK"), _match.Sim.AttackRangeOf(building)));
        _info.Text = info;
        // A mine's yield and reserve are in the panel already: its tooltip says what a mine is.
        _about.TooltipText = HudText.DescribeBuildingType(_match.Sim, building.Type, building.Type.IsMine ? null : building)
            .Replace("  ·  ", "\n");
    }

    /// <summary>What each recruit button last showed: why it is refused (if it is), the price (the doctrine changes it),
    /// in which language.</summary>
    private readonly List<(RecruitError Error, int Cost, int Text)> _recruitShown = new();

    private void UpdateRecruitButtons(Building building, bool own)
    {
        _recruitRow.Visible = own && building.IsComplete && _recruitButtons.Count > 0;
        if (!_recruitRow.Visible)
            return;
        for (int i = 0; i < _recruitButtons.Count; i++)
        {
            var (button, typeId) = _recruitButtons[i];
            // Buttons stay clickable: the simulation is the judge and explains a refusal with a message.
            var error = _match.Sim.CanRecruit(_match.LocalFactionId, building.Id, typeId);
            var type = _match.Sim.UnitTypeFor(_match.LocalFactionId, typeId); // as the player's doctrine trains it
            if (error == RecruitError.None && _match.Net is { ReservedGold: > 0 } net
                && _match.Sim.GetFaction(_match.LocalFactionId)!.Treasury.Gold - net.ReservedGold < type.Cost)
                error = RecruitError.NotEnoughGold;
            var shown = _recruitShown[i];
            if (!Changed(ref shown, (error, type.Cost, _textVersion)))
                continue;
            _recruitShown[i] = shown;
            // A kind not opened yet (too few barracks) is not shown at all.
            button.Visible = error != RecruitError.Locked;
            button.Text = $"{type.Cost} {Tr("HUD_GOLD_SHORT")}";
            button.AccessibilityName = $"{Names.Of(type)} {button.Text}";
            MarkAvailable(button, error == RecruitError.None);
            string about = HudText.DescribeUnitType(_match.Sim, type);
            button.TooltipText = error == RecruitError.None ? about : HudText.Describe(error) + "\n" + about;
        }
    }

    private (int Count, int Active, int Pending, int Text) _queueShown;

    /// <summary>How many are training (several side by side, a place per barracks) and how many wait: just the counts, one short line.</summary>
    private void UpdateQueue(Building building, bool own)
    {
        bool training = own && building.Queue.Count > 0;
        int pending = own ? _match.Net?.PendingRecruits(building.Id) ?? 0 : 0;
        _queue.Visible = training || pending > 0;
        _progress.Visible = training;
        if (!_queue.Visible) return;
        if (training) _progress.Value = building.Queue[0].Progress * 100f;
        int active = Mathf.Min(_match.Sim.TrainingSlots(building), building.Queue.Count);
        if (!Changed(ref _queueShown, (building.Queue.Count, active, pending, _textVersion)))
            return;
        int waiting = building.Queue.Count - active;
        _queue.Text = (training ? string.Format(Tr("HUD_TRAINING"), active) : "")
            + (waiting > 0 ? string.Format(Tr("HUD_QUEUED"), waiting) : "")
            + (pending > 0 ? (training ? "\n" : "") + string.Format(Tr("HUD_PENDING_TROOPS"), pending) : "");
    }

    /// <summary>
    /// The level section of a tower's or mine's panel: its level, the button for the next one (cost, hotkey U, and
    /// what changes in the tooltip), or the progress of the upgrade under way.
    /// </summary>
    private (int Id, int Tier, int Progress, UpgradeError Error, int Text) _upgradeShown;

    private void UpdateUpgrade(Building building, bool own)
    {
        var type = building.Type;
        bool visible = own && building.IsComplete && type.MaxTier > 1;
        _upgradeTitle.Visible = visible;
        _upgradeButton.Visible = visible && !building.IsUpgrading && type.NextTier != null;
        _upgradeProgress.Visible = visible && building.IsUpgrading;
        if (!visible)
            return;

        var error = _match.Sim.CanUpgrade(_match.LocalFactionId, building.Id);
        int progress = building.IsUpgrading ? (int)(building.UpgradeProgress * 100f) : -1;
        if (!Changed(ref _upgradeShown, (building.Id, type.Tier, progress, error, _textVersion)))
            return;
        if (building.IsUpgrading)
        {
            _upgradeTitle.Text = string.Format(Tr("HUD_UPGRADING"), type.Tier + 1, building.UpgradeProgress * 100f);
            _upgradeProgress.Value = building.UpgradeProgress * 100f;
            return;
        }
        _upgradeTitle.Text = string.Format(Tr(type.NextTier == null ? "HUD_LEVEL_MAX" : "HUD_LEVEL"), type.Tier, type.MaxTier);
        if (type.NextTier is not { } next)
            return;
        _upgradeButton.Text = string.Format(Tr("HUD_UPGRADE_BUTTON"), next.Tier, type.UpgradeCost);
        MarkAvailable(_upgradeButton, error == UpgradeError.None);
        string changes = HudText.DescribeUpgrade(type, next);
        _upgradeButton.TooltipText = error == UpgradeError.None ? changes : HudText.Describe(error) + "\n" + changes;
    }

    /// <summary>The demolish button: what pulling the building down gives back; a second press within seconds does it.</summary>
    private (int Id, bool Armed, int Refund, int Lock, int Text) _demolishShown;

    private void UpdateDemolish(Building building, bool own)
    {
        var error = _match.Sim.CanDemolish(_match.LocalFactionId, building.Id, out int refund);
        _demolishButton.Visible = own && error is DemolishError.None or DemolishError.UnderAttack;
        _demolishButton.Disabled = error == DemolishError.UnderAttack;
        if (!_demolishButton.Visible)
            return;
        bool armed = _demolishArmed is { } a && a.BuildingId == building.Id && Time.GetTicksMsec() < a.UntilMs;
        int left = Mathf.CeilToInt(building.DemolitionTicksLeft / (float)Simulation.TicksPerSecond);
        if (!Changed(ref _demolishShown, (building.Id, armed, refund, left, _textVersion)))
            return;
        if (left > 0)
        {
            _demolishArmed = null;
            _demolishButton.Text = string.Format(Tr("HUD_DEMOLISH_WAIT"), left);
            _demolishButton.TooltipText = Tr("ERR_DEMOLISH_ATTACK");
            _demolishButton.Modulate = ProblemColor;
            return;
        }
        _demolishButton.Text = string.Format(Tr(armed ? "HUD_DEMOLISH_CONFIRM" : "HUD_DEMOLISH"), refund);
        _demolishButton.Modulate = armed ? ProblemColor : Colors.White;
        _demolishButton.TooltipText = string.Format(Tr("HUD_DEMOLISH_TOOLTIP"), _match.Sim.Rules.DemolishRefundPercent);
    }

    /// <summary>Delete or the panel button: the first press asks, the second (within three seconds) pulls the building down.</summary>
    private void DemolishSelected()
    {
        if (_match.Selection.BuildingId is not { } id || _match.Sim.CanDemolish(_match.LocalFactionId, id, out _) != DemolishError.None)
            return;
        if (_demolishArmed is { } a && a.BuildingId == id && Time.GetTicksMsec() < a.UntilMs)
        {
            _demolishArmed = null;
            _match.Issue(new DemolishCommand(_match.LocalFactionId, id));
            return;
        }
        _demolishArmed = (id, Time.GetTicksMsec() + DemolishConfirmMs);
    }

    /// <summary>U: upgrade the selected building, the same as its panel button.</summary>
    private void UpgradeSelected()
    {
        if (_match.Selection.BuildingId is { } id && _match.Sim.GetBuilding(id) is { } building
            && building.FactionId == _match.LocalFactionId && building.Type.MaxTier > 1)
            _match.Issue(new UpgradeCommand(_match.LocalFactionId, id));
    }

    /// <summary>Four recruit buttons to a row of the building panel (340 wide, 4 apart).</summary>
    private const float RecruitButtonWidth = 82f;

    private void RebuildRecruitButtons(Building building)
    {
        foreach (var (button, _) in _recruitButtons)
        {
            _shownAvailable.Remove(button);
            button.QueueFree();
        }
        _recruitButtons.Clear();
        _recruitShown.Clear();

        foreach (string typeId in building.Type.Recruits)
        {
            var button = new Button
            {
                FocusMode = Control.FocusModeEnum.None,
                Icon = Icons.Unit(typeId, FactionColors.Get(_match.LocalFactionId)),
                // A quarter of the panel each, however many kinds are open: the grid never changes its look.
                CustomMinimumSize = new Vector2(RecruitButtonWidth, 0),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            // Compact like the build bar, so four fit in a row of the panel.
            button.AddThemeConstantOverride("icon_max_width", 22);
            button.AddThemeConstantOverride("h_separation", 4);
            button.AddThemeFontSizeOverride("font_size", 13);
            int buildingId = building.Id;
            // Shift orders five at once (the queue has no limit, only the army cap).
            button.Pressed += () =>
            {
                int count = Input.IsKeyPressed(Key.Shift) ? ShiftRecruitCount : 1;
                for (int i = 0; i < count; i++)
                    _match.Issue(new RecruitCommand(_match.LocalFactionId, buildingId, typeId));
            };
            _recruitRow.AddChild(button);
            _recruitButtons.Add((button, typeId));
            _recruitShown.Add(((RecruitError)(-1), -1, -1));
        }
    }
}
