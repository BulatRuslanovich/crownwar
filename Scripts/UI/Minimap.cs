using System.Collections.Generic;
using System.Linq;
using Godot;
using Warcrown.Core;
using Warcrown.Sim.Core;
using Warcrown.Sim.World;
using Warcrown.World;

namespace Warcrown.UI;

/// <summary>
/// The whole map in the corner: terrain, the fog of war, gold, buildings and units the player can see, enemy
/// buildings scouted earlier (dimmed, as last seen), blinking rings where the player is attacked, the night, and
/// the camera's view; in Defense, pulsing arrows where the next wave will come in. Left click or drag moves the camera; right click sends the selected troops (advancing with
/// Ctrl), or sets the rally point of a selected castle or barracks, like a right click on the map itself.
/// </summary>
public partial class Minimap : Control
{
    private static readonly Color ViewFrame = new("ffe3a3");
    private static readonly Color Gold = UiPalette.Gold;
    private static readonly Color Unexplored = new(0.028f, 0.066f, 0.125f, 0.70f);
    private static readonly Color Remembered = new(0.10f, 0.125f, 0.16f, 0.39f);
    private static readonly Color Parchment = new("dbbd82");
    private static readonly Color Ink = new("362b24");
    private static readonly Color Sea = new("3b88a8");
    private static readonly Color AlertColor = UiPalette.Hostile;
    private static readonly Color NightShade = new(0.05f, 0.08f, 0.25f, 0.35f);
    private static readonly Color Moon = new("e8ecff");
    private const float AlertSeconds = 4f;

    /// <summary>Enemy buildings as last seen: (owner, top-left cell, size), kept while they are in the fog.</summary>
    private readonly Dictionary<int, (int Faction, Cell Anchor, int Size)> _scouted = new();
    private readonly List<(System.Numerics.Vector2 Position, float Age)> _alerts = new();
    private readonly List<int> _forgotten = new();

    private MatchController _match = null!;
    private ImageTexture _terrain = null!;
    private FogPainter _fog = null!;
    private readonly Node2D _overlay = new() { Name = "CameraAndAlerts" };
    private Rect2 _area;
    private float _tileScale;
    private int _drawnTick = -1;
    private Rect2 _drawnView;
    private bool _dragging;
    private bool _waveVisible;

    /// <summary>Seconds since the match began on this screen, for the pulse of the wave arrows.</summary>
    private float _time;

    public void Initialize(MatchController match)
    {
        _match = match;
        var map = match.Sim.Map;
        var dimensions = new Vector2(map.Width, map.Height);
        CustomMinimumSize = (dimensions * Mathf.Min(236f / dimensions.X, 180f / dimensions.Y)).Ceil();
        _terrain = TerrainTexture(map, match.BiomeAt);
        _fog = new FogPainter(map.Width, map.Height, Unexplored, Remembered);
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(_overlay);
        _overlay.Draw += DrawOverlay;
        Resized += UpdateLayout;
        UpdateLayout();

        match.AttackAlerted += position => _alerts.Add((position, 0f));
    }

    internal static ImageTexture TerrainTexture(TileGrid map, System.Func<Cell, Biome> biome)
    {
        using var image = Image.CreateEmpty(map.Width, map.Height, false, Image.Format.Rgba8);

        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                var cell = new Cell(x, y);
                var terrain = map.GetTerrain(cell);
                var colour = Biomes.MinimapColor(biome(cell), terrain);
                bool coast = (x > 0 && map.GetTerrain(new Cell(x - 1, y)) == Terrain.Water)
                    || (y > 0 && map.GetTerrain(new Cell(x, y - 1)) == Terrain.Water);
                var wash = terrain switch
                {
                    Terrain.Water => Sea,
                    Terrain.Road or Terrain.Bridge => new Color("95623b"),
                    Terrain.Forest => colour.Lerp(Ink, 0.35f),
                    Terrain.Mountain => (x + y) % 4 == 0 ? Ink : colour,
                    _ => coast ? Ink : colour.Lerp(Parchment, 0.56f),
                };
                image.SetPixel(x, y, wash.Darkened(((x * 53 ^ y * 97) % 13) * 0.006f));
            }

        return ImageTexture.CreateFromImage(image);
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        bool fogChanged = _fog.Refresh(_match.Fog);

        if (_match.Sim.Tick != _drawnTick || fogChanged)
        {
            _drawnTick = _match.Sim.Tick;
            UpdateScouted();
            QueueRedraw();
        }

        bool hadAlerts = _alerts.Count > 0;

        for (int i = _alerts.Count - 1; i >= 0; i--)
        {
            var (position, age) = _alerts[i];

            if (age + (float)delta >= AlertSeconds)
                _alerts.RemoveAt(i);
            else
                _alerts[i] = (position, age + (float)delta);
        }

        // Camera motion and blinking alerts never invalidate the army and terrain underneath.
        var view = _match.Camera.VisibleRect;
        bool incoming = _match.Sim.Defense is { IncomingFrom.Count: > 0 };

        if (hadAlerts || incoming || _waveVisible || view != _drawnView)
        {
            _waveVisible = incoming;
            _drawnView = view;
            _overlay.QueueRedraw();
        }
    }

    private void UpdateLayout()
    {
        var map = _match.Sim.Map;
        var dimensions = new Vector2(map.Width, map.Height);
        var size = Size;
        _tileScale = Mathf.Min(size.X / dimensions.X, size.Y / dimensions.Y);

        var extent = dimensions * _tileScale;
        _area = new Rect2((size - extent) / 2, extent);

        QueueRedraw();
        _overlay.QueueRedraw();
    }

    /// <summary>
    /// Remembers enemy buildings while in sight; forgets one once its ground is in sight again and it is gone
    /// (destroyed or pulled down while nobody watched).
    /// </summary>
    private void UpdateScouted()
    {
        var sim = _match.Sim;

        foreach (var building in sim.Buildings)
        {
            if (!_match.IsFriendly(building.FactionId) && !_match.IsHidden(building))
                _scouted[building.Id] = (building.FactionId, building.Anchor, building.Type.Size);
        }

        _forgotten.Clear();
        foreach (var (id, seen) in _scouted)
        {
            bool visibleNow = sim.GetBuilding(id) is { } b && !_match.IsHidden(b);
            if (!visibleNow && _match.Fog.IsAnyVisible(seen.Anchor, seen.Size))
                _forgotten.Add(id);
        }

        foreach (int id in _forgotten)
            _scouted.Remove(id);
    }

    private Vector2 ToMinimap(System.Numerics.Vector2 sim) =>
        _area.Position + new Vector2(sim.X, sim.Y) * _tileScale;

    public override void _Draw()
    {
        var area = _area;
        float s = _tileScale;
        DrawTextureRect(_terrain, area, tile: false);

        for (int i = 1; i < 4; i++)
        {
            var grid = Ink with { A = 0.19f };
            float x = area.Position.X + area.Size.X * i / 4;
            float y = area.Position.Y + area.Size.Y * i / 4;
            DrawLine(new Vector2(x, area.Position.Y), new Vector2(x, area.End.Y), grid);
            DrawLine(new Vector2(area.Position.X, y), new Vector2(area.End.X, y), grid);
        }

        foreach (var deposit in _match.Sim.Deposits)
        {
            var color = deposit.IsExhausted ? Gold.Darkened(0.55f) : Gold;
            var ore = new Rect2(ToMinimap(new(deposit.Anchor.X, deposit.Anchor.Y)), Vector2.One * GoldDeposit.Size * s);
            DrawRect(ore.Grow(0.8f), Ink);
            DrawRect(ore, color);
        }

        // Scouted enemy buildings now in the fog: dimmed, where they were last seen.
        foreach (var (id, seen) in _scouted)
        {
            if (_match.Sim.GetBuilding(id) is { } live && !_match.IsHidden(live))
                continue; // drawn live below

            var rect = new Rect2(ToMinimap(new(seen.Anchor.X, seen.Anchor.Y)), Vector2.One * seen.Size * s);
            DrawRect(rect.Grow(0.5f), Colors.Black with { A = 0.6f });
            DrawRect(rect, FactionColors.Get(seen.Faction).Darkened(0.35f) with { A = 0.75f });
        }

        foreach (var building in _match.Sim.Buildings)
        {
            if (_match.IsHidden(building))
                continue;

            var color = FactionColors.Get(building.FactionId);
            var rect = new Rect2(ToMinimap(new(building.Anchor.X, building.Anchor.Y)), Vector2.One * building.Type.Size * s);
            DrawRect(rect.Grow(0.5f), Colors.Black);
            DrawRect(rect, building.IsComplete ? color : color with { A = 0.5f });

            if (building.Type.IsCapital && building.IsComplete)
            {
                // A crenellated marker remains distinct from towers even on the largest maps.
                var at = rect.GetCenter().Round();
                DrawRect(new Rect2(at.X - 4, at.Y - 4, 9, 8), UiPalette.Outline);
                DrawRect(new Rect2(at.X - 3, at.Y - 1, 7, 4), color.Lightened(0.22f));

                for (int x = -3; x <= 3; x += 3)
                    DrawRect(new Rect2(at.X + x, at.Y - 3, 1, 2), ViewFrame);
            }
        }

        foreach (var unit in _match.Sim.Units)
        {
            if (_match.IsHidden(unit))
                continue;

            var p = ToMinimap(unit.Position);

            if (unit.IsCaravan)
            {
                DrawCircle(p, 3.8f, UiPalette.Outline);
                DrawCircle(p, 3f, FactionColors.Get(unit.FactionId));
                DrawCircle(p, 1.8f, UiPalette.Gold);
            }
            else
                DrawRect(new Rect2(p - Vector2.One, Vector2.One * 2.5f), FactionColors.Get(unit.FactionId));
        }

        DrawTextureRect(_fog.Texture, area, tile: false);

        if (_match.Sim.IsNight)
        {
            DrawRect(area, NightShade);

            // A crescent moon in the corner.
            var moon = area.Position + new Vector2(area.Size.X - 9f, 9f);
            _match.Disc.Draw(this, moon, 5f, Moon);
            _match.Disc.Draw(this, moon + new Vector2(2.5f, -1.5f), 4.2f, new Color(0.08f, 0.1f, 0.2f));
        }
    }

    private void DrawOverlay()
    {
        var area = _area;
        float s = _tileScale;

        // Where the player is attacked: a ring pulsing out, blinking.
        foreach (var (position, age) in _alerts)
        {
            float phase = age % 1f;
            if ((int)(age * 4f) % 2 == 1 && age > AlertSeconds - 1.5f)
                continue;

            _overlay.DrawArc(ToMinimap(position), 2f + 8f * phase, 0f, Mathf.Tau, 16, AlertColor with { A = 1f - phase }, 1.5f);
            _overlay.DrawRect(new Rect2(ToMinimap(position) - Vector2.One * 1.5f, Vector2.One * 3f), AlertColor);
        }

        DrawIncomingWave();

        // What the camera shows.
        var shown = _match.Camera.VisibleRect;
        var view = new Rect2(area.Position + shown.Position / SimConvert.TileSize * s, shown.Size / SimConvert.TileSize * s).Intersection(area);
        _overlay.DrawRect(area.Grow(2), new Color("a88251"), filled: false, width: 1f);
        _overlay.DrawRect(area, Ink, filled: false, width: 1f);

        // Keep the north star inside the top-left corner of the frame.
        var north = area.Position + new Vector2(8, 8);
        _match.Disc.Draw(_overlay, north, 6, Ink);
        _overlay.DrawLine(north + Vector2.Up * 6, north + Vector2.Down * 6, Parchment, 1);
        _overlay.DrawLine(north + Vector2.Left * 5, north + Vector2.Right * 5, Parchment, 1);
        _overlay.DrawColoredPolygon(new[] { north + Vector2.Up * 6, north + Vector2.Left * 2,
            north + Vector2.Down * 2, north + Vector2.Right * 2 }, ViewFrame);
        _overlay.DrawRect(view, UiPalette.Outline, filled: false, width: 3f);
        _overlay.DrawRect(view, ViewFrame, filled: false, width: 1f);
    }

    /// <summary>Defense: an arrow at each point the announced wave will come in from, pointing to the middle.</summary>
    private void DrawIncomingWave()
    {
        if (_match.Sim.Defense is not { IncomingFrom.Count: > 0 } defense)
            return;

        var middle = ToMinimap(new System.Numerics.Vector2(_match.Sim.Map.Width / 2f, _match.Sim.Map.Height / 2f));
        float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 8f);

        foreach (var from in defense.IncomingFrom)
        {
            var at = ToMinimap(from);
            var dir = (middle - at).Normalized();
            var side = new Vector2(-dir.Y, dir.X);
            float size = 6f + 2f * pulse;
            var tip = at + dir * size;
            var points = new[] { tip, at - dir * size * 0.4f + side * size * 0.7f, at - dir * size * 0.4f - side * size * 0.7f };
            _overlay.DrawColoredPolygon(points, AlertColor with { A = 0.6f + 0.4f * pulse });
            _overlay.DrawPolyline(new[] { points[0], points[1], points[2], points[0] }, Colors.Black, 1f);
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
                _dragging = left.Pressed;
                if (left.Pressed)
                    LookAt(left.Position);

                AcceptEvent();
                break;

            case InputEventMouseMotion motion when _dragging:
                LookAt(motion.Position);
                AcceptEvent();
                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } rally
                when _match.SelectedRallyBuilding() is { } producer:
                _match.Issue(new SetRallyCommand(_match.LocalFactionId, producer.Id, ToSim(rally.Position)));
                AcceptEvent();
                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right when _match.Selection.Count > 0:
                var mode = right.CtrlPressed ? MoveMode.AttackMove : MoveMode.Move;
                _match.Issue(new MoveCommand(_match.LocalFactionId, _match.Selection.Ids.ToArray(), ToSim(right.Position), mode));
                AcceptEvent();
                break;
        }
    }

    private System.Numerics.Vector2 ToSim(Vector2 local)
    {
        var tiles = (local - _area.Position) / _tileScale;
        return new System.Numerics.Vector2(
            Mathf.Clamp(tiles.X, 0.5f, _match.Sim.Map.Width - 0.5f), Mathf.Clamp(tiles.Y, 0.5f, _match.Sim.Map.Height - 0.5f));
    }

    private void LookAt(Vector2 local) => _match.Camera.CenterOn(SimConvert.ToWorld(ToSim(local)));
}
