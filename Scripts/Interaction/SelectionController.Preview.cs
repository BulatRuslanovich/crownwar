using System.Collections.Generic;
using System.Linq;
using Godot;
using Warcrown.Core;
using Warcrown.Sim.Core;
using Warcrown.Sim.Units;
using Warcrown.Sim.World;
using Warcrown.UI;
using Num = System.Numerics.Vector2;

namespace Warcrown.Interaction;

/// <summary>A local sketch until the destination tick arrives. No predicted unit moves, targets or resources.</summary>
public partial class SelectionController
{
    private Command? _preview;
    private Pathfinder? _previewPaths;
    private TileGrid? _previewMap;
    private readonly HashSet<Cell> _blocked = new();
    private readonly HashSet<Cell> _visibleWalls = new();
    private bool _hasGoal;

    // Routing against the live grid would reveal enemy construction behind fog from the shape of the dotted path.
    // Reuse a local copy of the public terrain and refresh it only when the visible footprints change.
    private TileGrid KnownGround()
    {
        if (_previewMap == null)
        {
            var sim = _match.Sim.Map;
            var terrain = new Terrain[sim.Width * sim.Height];

            for (int y = 0; y < sim.Height; y++)
                for (int x = 0; x < sim.Width; x++)
                    terrain[y * sim.Width + x] = sim.GetTerrain(new Cell(x, y));

            _previewMap = new TileGrid(sim.Width, sim.Height, terrain);
            _previewPaths = new Pathfinder(_previewMap);
        }

        _visibleWalls.Clear();

        foreach (var b in _match.Sim.Buildings)
            if (!_match.IsHidden(b))
                _visibleWalls.UnionWith(b.Footprint);

        if (!_blocked.SetEquals(_visibleWalls))
        {
            foreach (var cell in _blocked)
                _previewMap.SetOccupied(cell, 1, false, relabel: false);

            _blocked.Clear();
            _blocked.UnionWith(_visibleWalls);

            foreach (var cell in _blocked)
                _previewMap.SetOccupied(cell, 1, true, relabel: false);

            _previewMap.Relabel();
        }

        return _previewMap;
    }

    private readonly Dictionary<(string Kind, int Owner), Texture2D> _ghosts = new();
    private readonly List<(Texture2D Sprite, Vector2 At)> _spots = new();
    private readonly List<Vector2> _line = new();
    private Vector2 _goal;

    private void RefreshOrder()
    {
        if (_match.Net is not { } net)
            return;

        var order = net.Orders.LastOrDefault(o => o.Command is MoveCommand or AttackCommand or SetRallyCommand)?.Command;
        if (ReferenceEquals(order, _preview))
            return;

        _preview = order;
        _hasGoal = false;
        _spots.Clear();
        _line.Clear();
        QueueRedraw();

        if (order is SetRallyCommand { Point: { } rally })
        {
            _goal = SimConvert.ToWorld(rally);
            _hasGoal = true;
            return;
        }

        var sim = _match.Sim;

        if (order is AttackCommand strike && sim.GetEntity(strike.TargetId) is { } enemy
            && (_match.IsFriendly(enemy.FactionId) || _match.Fog.IsVisible(enemy.Position)))
        {
            _goal = SimConvert.ToWorld(enemy.Position);
            _hasGoal = true;
            return;
        }

        if (order is not MoveCommand move)
            return;

        _goal = SimConvert.ToWorld(move.Target);

        var units = move.UnitIds.Select(sim.GetUnit).OfType<Unit>().Where(u => u.ControlledBy(_match.LocalFactionId)).ToList();
        if (units.Count == 0)
            return;

        _hasGoal = true;

        var map = KnownGround();
        var front = units.OrderBy(u => u.Type.IsFlying).ThenBy(u => Num.DistanceSquared(move.Target, u.Position)).First();
        bool air = front.Type.IsFlying;
        int component = map.ComponentOf(Cell.FromPosition(front.Position));
        var goal = air ? Cell.FromPosition(move.Target) : map.FindNearestInComponent(Cell.FromPosition(move.Target), component, 64);
        if (goal == null)
            return;

        var center = goal == Cell.FromPosition(move.Target) ? move.Target : goal.Value.Center;
        var group = units.Where(u => u.Type.IsFlying == air).OrderBy(u => Num.DistanceSquared(u.Position, center))
            .ThenBy(u => u.Id).Take(120).ToList();
        float radius = group.Max(u => u.Type.Radius);
        var slots = air ? Formation.ComputeAirSlots(map, center, group.Count, radius * 2f)
                        : Formation.ComputeSlots(map, center, group.Count, radius);

        for (int i = 0; i < slots.Count; i++)
        {
            var key = (group[i].Type.Id, group[i].FactionId);
            if (!_ghosts.TryGetValue(key, out var texture))
                _ghosts[key] = texture = Icons.Unit(key.Id, FactionColors.Get(key.FactionId));
            _spots.Add((texture, SimConvert.ToWorld(slots[i])));
        }

        _line.Add(SimConvert.ToWorld(front.Position));

        if (!air && _previewPaths!.FindPath(front.Position, center, front.Type.Radius) is { } path)
            foreach (var point in path)
                _line.Add(SimConvert.ToWorld(point));
        else
            _line.Add(_goal);
    }

    private void DrawOrder()
    {
        if (!_hasGoal)
            return;

        Color tint = _preview is AttackCommand or MoveCommand { Mode: MoveMode.AttackMove } ? AttackMarkerColor : RallyColor;
        float width = 1.5f / _match.Camera.ZoomLevel;

        for (int i = 1; i < _line.Count; i++)
            if (_line[i].DistanceSquaredTo(_line[i - 1]) > 1)
                DrawDashedLine(_line[i - 1], _line[i], tint with { A = 0.8f }, width, 8);

        foreach (var (sprite, at) in _spots)
            DrawTexture(sprite, (at - new Vector2(sprite.GetWidth() * 0.5f, sprite.GetHeight())).Round(),
                new Color(1, 1, 1, 0.48f));
        DrawArc(_goal, 13, 0, Mathf.Tau, 24, tint, width);
    }
}
