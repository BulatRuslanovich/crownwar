using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;
using Warcrown.Core;
using Warcrown.Sim.Units;

namespace Warcrown.Units;

/// <summary>
/// Creates a <see cref="UnitView"/> when a unit comes into view, positioned with interpolation between ticks,
/// and drops views (and selection) of units that died. Also draws the planned route of selected units. Flyers go in a
/// layer of their own just above the actors (<see cref="Air"/>), so they pass over roofs and towers.
/// </summary>
public partial class UnitsView : Node2D
{
    private static readonly Color PathColor = new(1f, 1f, 1f, 0.45f);

    private readonly Dictionary<int, UnitView> _views = new();
    private readonly List<int> _gone = new();
    private readonly List<Vector2> _pathPoints = new();
    private readonly Dictionary<Vector2I, int> _density = new();
    private readonly List<(int Faction, Vector2 Center, int Count)> _groups = new();
    private Node2D _markers = null!;
    private MatchController _match = null!;
    private World.EffectsView _dust = null!;
    private float _hoofTime;
    private Audio.MatchSounds _sounds = null!;
    private OverviewBatches? _batches;

    /// <summary>Where flyers are drawn: y-sorted among themselves, over everything on the ground.</summary>
    public Node2D Air { get; private set; } = null!;

    public void Initialize(MatchController match)
    {
        _match = match;
        _sounds = match.GetNode<Audio.MatchSounds>("Sounds");
        _dust = match.GetNode<World.EffectsView>("GroundEffects");

        var actors = GetParent();
        Air = new Node2D { Name = "AirUnits", YSortEnabled = true };
        actors.GetParent().AddChild(Air);
        actors.GetParent().MoveChild(Air, actors.GetIndex() + 1);
        _markers = new Node2D { Name = "GroupMarkers" };
        Air.AddSibling(_markers);
        _markers.Draw += DrawGroups;
    }

    private readonly List<UnitView> _visible = new();

    /// <summary>The visible unit views, including the margin for shadows.</summary>
    public IReadOnlyList<UnitView> Views => _visible;

    public override void _Process(double delta)
    {
        bool overview = !_match.IsShowcase && _match.Camera.ZoomLevel <= 0.25f;

        // Keep individual selection rings interleaved with their sprites while issuing orders.
        bool batch = overview && _match.Selection.Count == 0;
        if (batch)
            _batches ??= new OverviewBatches(this, GetNode<Buildings.BuildingsView>("../BuildingsView"));

        bool hadGroups = _groups.Count > 0;
        _groups.Clear();
        _density.Clear();

        bool distant = _match.Camera.ZoomLevel <= 0.5f;
        _hoofTime += (float)delta;

        bool stride = _hoofTime >= 0.2f;
        if (stride)
            _hoofTime %= 0.2f;

        var viewport = _match.Camera.VisibleRect;

        // Include a dragon's altitude, a promotion bounce and shadows at sunset.
        var bounds = viewport.Grow(160);
        int horses = 0;
        var gallop = System.Numerics.Vector2.Zero;
        float nearest = float.MaxValue;
        _visible.Clear();

        float alpha = _match.InterpolationAlpha;

        foreach (var unit in _match.Sim.Units)
        {
            var position = InterpolatedPosition(unit, alpha);

            if (!bounds.HasPoint(position) || _match.IsHidden(unit))
            {
                if (_views.TryGetValue(unit.Id, out var hidden))
                    hidden.Cull();
                continue;
            }

            if (!_views.TryGetValue(unit.Id, out var view))
            {
                view = new UnitView { Name = $"Unit{unit.Id}" };
                view.Initialize(unit, _match.UnitSheets, showOverlay: !_match.IsShowcase);
                _views.Add(unit.Id, view);
                (unit.Type.IsFlying ? Air : this).AddChild(view);

                if (_started && _newcomers.Contains(unit.Id))
                    view.Pop(); // a recruit (the armies there from the start just stand)
            }

            bool grouped = batch && !unit.Type.IsFlying;
            view.Animate(position, (float)delta, grouped);

            if (grouped)
                _batches!.Add(view);

            _visible.Add(view);
            view.Selected = _match.Selection.Contains(unit.Id);

            if (!distant)
            {
                if (stride && unit.Type.Id == "cavalry" && unit.State == UnitState.Moving && viewport.HasPoint(view.Feet))
                {
                    var step = SimConvert.ToWorld(unit.Position - unit.PreviousPosition);
                    if (horses++ < 36 && step.LengthSquared() >= 0.01f)
                        _dust.HoofDust(view.Feet, step);

                    float distance = viewport.GetCenter().DistanceSquaredTo(view.Feet);

                    if (distance < nearest)
                    {
                        nearest = distance;
                        gallop = unit.Position;
                    }
                }

                var cell = (Vector2I)(view.Feet / 64f);
                _density[cell] = _density.GetValueOrDefault(cell) + 1;
            }

            if (overview && viewport.HasPoint(view.Feet))
                CountVisible(unit.FactionId, view.Feet);
        }

        if (horses > 0 && !_match.IsShowcase)
            _sounds.Gallop(gallop, horses);

        var light = Colors.White.Lerp(_match.LightBoost, 0.68f);

        foreach (var view in _visible)
        {
            bool compact = distant || _density.GetValueOrDefault((Vector2I)(view.Feet / 64f)) >= 3;
            view.UpdateAppearance(compact, light);
        }

        _batches?.Flush(light);

        if (overview || hadGroups)
            _markers.QueueRedraw();

        _newcomers.Clear();

        if (_lastCleanup != (_match.Sim.Tick, _match.Selection.Version))
            RemoveLostUnits();

        // The routes of selected marching units follow them every frame; once none marches, one more draw clears them.
        _started = true;

        bool routes = AnySelectedMarching();
        if (routes || _drewRoutes)
            QueueRedraw();

        _drewRoutes = routes;
    }

    private void RemoveLostUnits()
    {
        _gone.Clear();

        // A unit selected by a hotkey can be lost before the camera ever sees it.
        foreach (int id in _match.Selection.Ids)
        {
            if (_match.Sim.GetUnit(id)?.ControlledBy(_match.LocalFactionId) != true)
                _gone.Add(id);
        }

        foreach (int id in _gone)
            _match.Selection.Remove(id);

        _gone.Clear();
        foreach (var (id, view) in _views)
        {
            if (_match.Sim.GetUnit(id) != null)
                continue;

            view.QueueFree();
            _gone.Add(id);
        }

        foreach (int id in _gone)
            _views.Remove(id);

        _lastCleanup = (_match.Sim.Tick, _match.Selection.Version);
    }

    // Only observed soldiers enter these counts. No last-known group survives loss of sight.
    private void CountVisible(int faction, Vector2 position)
    {
        const float reach = 5 * SimConvert.TileSize;

        for (int i = 0; i < _groups.Count; i++)
        {
            var group = _groups[i];
            if (group.Faction != faction || group.Center.DistanceSquaredTo(position) > reach * reach)
                continue;

            _groups[i] = (faction, group.Center.Lerp(position, 1f / (group.Count + 1)), group.Count + 1);

            return;
        }

        _groups.Add((faction, position, 1));
    }

    private readonly List<Vector2> _placed = new();

    private void DrawGroups()
    {
        _placed.Clear();
        var font = ThemeDB.FallbackFont;
        foreach (var (faction, center, count) in _groups)
        {
            if (count < 2)
                continue;

            var point = center - new Vector2(0, 76);

            for (int i = 0; i < _placed.Count; i++)
            {
                if (point.DistanceSquaredTo(_placed[i]) >= 96 * 96)
                    continue;

                point.Y -= 96;
                i = -1;
            }

            _placed.Add(point);

            var team = _match.Lit(FactionColors.Get(faction));
            _markers.DrawLine(center, point, team, 5);
            _match.Disc.Draw(_markers, point, 46, new Color("20192b"));
            _match.Disc.Draw(_markers, point, 39, team);
            _match.Disc.Draw(_markers, point, 31, new Color("20192b"));
            _markers.DrawString(font, point + new Vector2(-40, 15), count.ToString(), HorizontalAlignment.Center,
                80, 42, _match.LightBoost);
        }
    }

    private bool _drewRoutes;
    private (int Tick, int Selection) _lastCleanup = (-1, -1);

    /// <summary>The first frame is over: units appearing from now on are newcomers.</summary>
    private bool _started;
    private readonly HashSet<int> _newcomers = new();

    /// <summary>The red pulse on a unit the player has just ordered an attack on.</summary>
    public void MarkTarget(int unitId)
    {
        if (_views.TryGetValue(unitId, out var view) && view.OnScreen)
            view.MarkTarget();
    }

    private bool AnySelectedMarching()
    {
        foreach (int id in _match.Selection.Ids)
        {
            if (_match.Sim.GetUnit(id) is { State: UnitState.Moving, Target: null })
                return true;
        }

        return false;
    }

    /// <summary>Strike and hit animations; the damage itself was already dealt by the simulation.</summary>
    public void OnSimEvent(Sim.Core.SimEvent e)
    {
        if (e is Sim.Core.UnitRecruited recruited)
            _newcomers.Add(recruited.UnitId);
        if (e is Sim.Core.UnitHealed healed && _views.TryGetValue(healed.HealerId, out var healer) && healer.OnScreen)
            healer.Bless();
        if (e is Sim.Core.UnitPromoted promoted && _views.TryGetValue(promoted.UnitId, out var veteran) && veteran.OnScreen)
            veteran.Promote();
        if (e is not Sim.Core.AttackLanded hit)
            return;

        if (!hit.Ranged && _views.TryGetValue(hit.AttackerId, out var attacker) && attacker.OnScreen)
            attacker.Lunge(SimConvert.ToWorld(hit.Position) - attacker.Feet);

        if (_views.TryGetValue(hit.TargetId, out var target) && target.OnScreen)
        {
            // Staggered away from whoever dealt the blow (an archer far off, a tower, a soldier in its face).
            var from = _match.Sim.GetUnit(hit.AttackerId)?.Position ?? _match.Sim.GetBuilding(hit.AttackerId)?.Position ?? hit.Position;
            target.Flash(SimConvert.ToWorld(hit.Position) - SimConvert.ToWorld(from));
        }
    }

    public override void _Draw()
    {
        float alpha = _match.InterpolationAlpha;

        foreach (int id in _match.Selection.Ids)
        {
            // Only marches: chase routes change every tick and would just flicker.
            if (_match.Sim.GetUnit(id) is not { State: UnitState.Moving, Target: null } unit)
                continue;

            _pathPoints.Clear();
            _pathPoints.Add(InterpolatedPosition(unit, alpha));

            for (int i = unit.PathIndex; i < unit.Path.Count; i++)
                _pathPoints.Add(SimConvert.ToWorld(unit.Path[i]));

            if (_pathPoints.Count < 2)
                continue;

            DrawPolyline(CollectionsMarshal.AsSpan(_pathPoints), PathColor, 2f, false);
            DrawRect(new Rect2(_pathPoints[^1] - Vector2.One * 2, Vector2.One * 4), PathColor);
        }
    }

    private static Vector2 InterpolatedPosition(Unit unit, float alpha) =>
        SimConvert.ToWorld(System.Numerics.Vector2.Lerp(unit.PreviousPosition, unit.Position, alpha));
}
