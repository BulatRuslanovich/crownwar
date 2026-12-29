using Godot;
using Warcrown.Core;
using Warcrown.Sim.Core;
using Warcrown.Sim.World;

namespace Warcrown.World;

public partial class WeatherView
{
    private float _nextFlock, _takeoff = -10;
    private Vector2 _roost;
    private int _flightSide;

    /// <summary>Startle one flock from a visible wood near a visible fight, once per skirmish.</summary>
    public void OnSimEvent(SimEvent e)
    {
        if (_time < _nextFlock || _match.Sim.IsNight || _match.Camera.ZoomLevel < 0.75f)
            return;

        var source = e switch
        {
            SplashLanded splash => splash.Position,
            BuildingDestroyed building => building.Position,
            StoneLanded stone => stone.Position,
            AttackLanded { Ranged: false } hit => hit.Position,
            _ => (System.Numerics.Vector2?)null,
        };
        if (source is not { } at || !_match.Camera.VisibleRect.HasPoint(SimConvert.ToWorld(at)) || !_match.Fog.IsVisible(at))
            return;

        _nextFlock = _time + 1; // bound the search even on open ground during a massed charge

        var map = _match.Sim.Map;
        var center = Cell.FromPosition(at);
        int best = 7 * 7 + 1;

        for (int dy = -7; dy <= 7; dy++)
            for (int dx = -7; dx <= 7; dx++)
            {
                int distance = dx * dx + dy * dy;
                var cell = new Cell(center.X + dx, center.Y + dy);
                if (distance >= best || !map.InBounds(cell) || map.GetTerrain(cell) != Terrain.Forest || !_match.Fog.IsVisible(cell))
                    continue;

                best = distance;
                _roost = SimConvert.ToWorld(cell.Center);
                _flightSide = dx < 0 ? -1 : 1;
                _takeoff = _time;
                _nextFlock = _time + 15;
            }
    }

    private void DrawFlock()
    {
        float age = _time - _takeoff;
        if (age >= 4)
            return;

        for (int i = 0; i < 6; i++)
        {
            float t = age - i * 0.085f;
            if (t <= 0)
                break;

            var bird = _roost + new Vector2(_flightSide * (t * (46 + i * 3) - i * 3),
                -38 * (1 - Mathf.Exp(-3 * t)) - t * (12 + i % 3 * 7) + Mathf.Sin(i * 5) * 9);
            var cell = Cell.FromPosition(SimConvert.ToSim(bird));
            if (!_match.Sim.Map.InBounds(cell) || !_match.Fog.IsVisible(cell))
                continue;

            DrawBird(bird, t * 13 + i, Mathf.Min(1, Mathf.Min(6 * t, 4 - age)));
        }
    }

    private void DrawBird(Vector2 at, float phase, float alpha)
    {
        var ink = new Color(0.07f, 0.08f, 0.12f, alpha);
        float wing = Mathf.Round(4 * Mathf.Sin(phase));
        var p = at.Round();

        for (int side = -1; side <= 1; side += 2)
        {
            var joint = p + new Vector2(3 * side, Mathf.Round(wing * 0.65f) - 1);
            DrawLine(p, joint, ink, 2);
            DrawLine(joint, p + new Vector2(6 * side, wing), ink, 1);
        }
    }

    private static readonly Color BladeShade = new("445c30"), BladeTip = new("98b464"), SeedHead = new("edcf82");

    private void DrawGrass()
    {
        var view = _match.Camera.VisibleRect.Grow(64);
        var map = _match.Sim.Map;
        const int tile = SimConvert.TileSize;

        // Vary the distance between patches, keeping the roots fixed as the camera moves.
        for (int y = Mathf.Max(0, (int)view.Position.Y / (2 * tile) * 2); y * tile < view.End.Y && y < map.Height; y += 2)
            for (int x = Mathf.Max(0, (int)view.Position.X / (2 * tile) * 2); x * tile < view.End.X && x < map.Width; x += 2)
            {
                uint hash = unchecked((uint)(x * 19349663 ^ y * 73856093 ^ _match.ActualSeed) * 2654435761u);
                if (hash % 5 > 1)
                    continue;

                var cell = new Cell(x + (int)(hash >> 11 & 1), y + (int)(hash >> 24 & 1));

                if (!map.InBounds(cell) || map.GetTerrain(cell) != Terrain.Grass || _match.BiomeAt(cell) != Biome.Meadow
                    || !_match.Fog.IsVisible(cell) || map.IsOccupied(cell))
                    continue;

                var at = SimConvert.ToWorld(cell.Center) + new Vector2((int)(hash % 11) - 5, (int)(hash >> 8) % 13 - 6);
                float gust = Mathf.Sin(at.X * 0.026f + at.Y * 0.041f - _windTravel * 0.11f + 1.5f);
                var tipColor = BladeTip.Lerp(SeedHead, 0.18f * (1 + gust));

                for (int i = -2; i <= 2; i++)
                {
                    var root = at + new Vector2(i * 2, i & 1);
                    float height = 4 + (hash >> ((i + 2) * 3) & 3);
                    float lean = Mathf.Round(i + 1 + gust * height * 0.34f);
                    var tip = root + new Vector2(lean, -height);
                    _grass.DrawLine(root, tip, BladeShade, 1);
                    _grass.DrawLine(root.Lerp(tip, 0.48f).Round(), tip, tipColor, 1);

                    if (height == 7 && (hash & 2) == 0)
                        _grass.DrawRect(new Rect2(tip + Vector2.Up, new Vector2(1, 2)), SeedHead);
                }
            }
    }

    // One stable point per patch of ground. Only nearby patches need drawing.
    private void DrawWildlife()
    {
        if (_match.Camera.ZoomLevel < 0.75f)
            return;

        DrawFlock();

        var view = _match.Camera.VisibleRect.Grow(160);
        var map = _match.Sim.Map;
        const int tile = SimConvert.TileSize;
        const int step = 3;

        for (int y = Mathf.Max(0, (int)view.Position.Y / (step * tile) * step); y * tile < view.End.Y && y < map.Height; y += step)
            for (int x = Mathf.Max(0, (int)view.Position.X / (step * tile) * step); x * tile < view.End.X && x < map.Width; x += step)
            {
                uint hash = unchecked((uint)(x * 73856093 ^ y * 19349663 ^ _match.ActualSeed) * 2654435761u);
                var cell = new Cell(x + (int)((hash >> 12) % step), y + (int)((hash >> 20) % step));
                if (!map.InBounds(cell) || !_match.Fog.IsVisible(cell) || map.IsOccupied(cell))
                    continue;

                var at = new Vector2(cell.X + 0.5f, cell.Y + 0.5f) * tile;
                float phase = hash % 1000 * 0.13f;
                float time = _time + phase;

                switch (map.GetTerrain(cell))
                {
                    case Terrain.Water:
                        if (_match.NightAmount > 0.03f)
                            DrawMoonlight(at, time, hash);

                        float t = time % 6f / 2f;

                        if (t < 1)
                        {
                            DrawSetTransform(at, 0, new Vector2(1, 0.42f));
                            DrawArc(Vector2.Zero, 3 + t * 14, 0, Mathf.Tau, 20, new Color(0.7f, 0.88f, 1, 0.47f * (1 - t)), 1.5f);
                            DrawSetTransform(Vector2.Zero);
                        }

                        break;

                    case Terrain.Forest when _match.Sim.IsNight:
                        if (_match.BiomeAt(cell) != Biome.Winter && hash % 3 != 0)
                            DrawFireflies(at, time);
                        break;

                    case Terrain.Forest:
                        if (_match.MorningLight > 0.02f && hash % 4 == 0)
                        {
                            var end = at + new Vector2(-54 + Mathf.Sin(time * 0.45f) * 5, 88);
                            var sun = new Color(1, 0.92f, 0.62f, _match.MorningLight * 0.2f);
                            var clear = sun with { A = 0 };
                            DrawPolygon(new[] { at, at + Vector2.Right * 8, end + Vector2.Right * 27, end },
                                new[] { sun, sun, clear, clear });
                            DrawPolygon(new[] { at + Vector2.Right * 12, at + Vector2.Right * 15, end + Vector2.Right * 42, end + Vector2.Right * 34 },
                                new[] { sun, sun, clear, clear });
                        }

                        if ((hash % 5 == 0 || _match.EveningLight > 0.4f && hash % 2 == 0) && time % 34f < 6)
                        {
                            float flight = time % 34f;

                            for (int i = 0; i < (_match.EveningLight > 0.4f ? 5 : 3); i++)
                            {
                                var bird = at + new Vector2(flight * 40 - 120 - i * 12, -flight * 9 + (i == 1 ? 7 : -i * 4));
                                DrawBird(bird, time * 10 + i, Mathf.Min(1, Mathf.Min(flight, 6 - flight) * 2));
                            }
                        }
                        break;

                    case Terrain.Grass when _match.BiomeAt(cell) == Biome.Meadow:
                        if (_match.Sim.IsNight)
                            break;

                        if (hash % 13 == 0)
                        {
                            var p = (at + new Vector2(10 * Mathf.Sin(time), 6 * Mathf.Cos(time * 1.7f))).Round();
                            int span = Mathf.Sin(time * 16) > 0 ? 3 : 1;
                            DrawRect(new Rect2(p - Vector2.Right * span, new Vector2(span * 2 + 1, 2)), new Color("f6c971"));
                            DrawRect(new Rect2(p, new Vector2(1, 3)), new Color("514032"));
                        }

                        if (hash % 9 == 0 && time % 42 < 3 && _match.BattleHeat < 1 && ClearTrail(cell))
                            DrawDeer(at, time % 42);

                        break;
                }
            }
    }

    private bool ClearTrail(Cell cell)
    {
        var map = _match.Sim.Map;

        for (int i = -2; i <= 2; i++)
        {
            var next = new Cell(cell.X + i, cell.Y);
            if (!map.InBounds(next) || map.IsOccupied(next) || map.GetTerrain(next) != Terrain.Grass || !_match.Fog.IsVisible(next))
                return false;
        }

        return true;
    }

    private void DrawDeer(Vector2 at, float t)
    {
        float alpha = Mathf.Min(1, Mathf.Min(t, 3 - t) * 3);
        float stride = Mathf.Sin(t * 14);
        var coat = new Color("ad7548") with { A = alpha };
        var legs = new Color("563e30") with { A = alpha };
        var p = (at + new Vector2(t * 44 - 66, -8 - 3 * Mathf.Abs(stride))).Round();
        DrawSetTransform(at + Vector2.Right * (t * 44 - 66), 0, new Vector2(1, 0.3f));
        _match.Disc.Draw(this, Vector2.Zero, 9, new Color(0.09f, 0.06f, 0.05f, alpha * 0.32f));
        DrawSetTransform(Vector2.Zero);

        for (int side = -1; side <= 1; side += 2)
            for (int leg = -1; leg <= 1; leg += 2)
                DrawLine(p + new Vector2(side * 5, 1), p + new Vector2(side * (5 + 5 * leg * stride), 9), legs, 1.5f);

        DrawRect(new Rect2(p + new Vector2(-7, -2), new Vector2(15, 6)), legs);
        DrawRect(new Rect2(p + new Vector2(-7, -3), new Vector2(14, 6)), coat);
        DrawRect(new Rect2(p + new Vector2(-5, -4), new Vector2(10, 2)), coat.Lightened(0.18f));
        DrawLine(p + Vector2.Right * 5, p + new Vector2(9, -9), coat, 4);
        DrawRect(new Rect2(p + new Vector2(8, -11), new Vector2(6, 4)), coat);
        DrawLine(p + new Vector2(9, -10), p + new Vector2(6, -14), legs, 2);
        DrawRect(new Rect2(p + new Vector2(10, -10), new Vector2(1, 1)), legs);
        DrawRect(new Rect2(p + new Vector2(13, -9), new Vector2(2, 2)), legs);
        DrawRect(new Rect2(p + new Vector2(10, -14), new Vector2(1, 3)), coat);
        DrawRect(new Rect2(p + new Vector2(-8, -4), new Vector2(3, 3)), new Color(1, 0.91f, 0.75f, alpha));
    }
}
