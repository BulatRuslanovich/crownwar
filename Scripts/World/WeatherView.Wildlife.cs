using Godot;
using Warcrown.Core;
using Warcrown.Sim.World;

namespace Warcrown.World;

public partial class WeatherView
{
    // One stable point per patch of ground. Only nearby patches need drawing.
    private void DrawWildlife()
    {
        if (_match.Camera.ZoomLevel < 0.75f)
            return;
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
                            float wing = Mathf.Round(3 * Mathf.Sin(time * 10 + i));
                            var ink = new Color(0.07f, 0.08f, 0.12f, Mathf.Min(1, Mathf.Min(flight, 6 - flight) * 2));
                            DrawLine(bird, bird + new Vector2(-5, wing), ink, 1.7f);
                            DrawLine(bird, bird + new Vector2(5, wing), ink, 1.7f);
                        }
                    }
                    break;
                case Terrain.Grass when _match.BiomeAt(cell) == Biome.Meadow:
                    if (hash % 3 == 0)
                    {
                        float bend = Mathf.Round(Mathf.Sin(time * 2) * 1.5f);
                        for (int i = -1; i <= 1; i++)
                            DrawLine(at + Vector2.Right * i, at + new Vector2(i * 3 + bend, -6 + Mathf.Abs(i) * 2), new Color("789651"), 1);
                    }
                    if (_match.Sim.IsNight)
                        break;
                    if (hash % 13 == 0)
                    {
                        var p = (at + new Vector2(10 * Mathf.Sin(time), 6 * Mathf.Cos(time * 1.7f))).Round();
                        int span = Mathf.Sin(time * 16) > 0 ? 3 : 1;
                        DrawRect(new Rect2(p - Vector2.Right * span, new Vector2(span * 2 + 1, 2)), new Color("f6c971"));
                        DrawRect(new Rect2(p, new Vector2(1, 3)), new Color("514032"));
                    }
                    if (hash % 9 == 0 && time % 42 < 3 && ClearTrail(cell))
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
