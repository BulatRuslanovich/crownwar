using Godot;
using Warcrown.Core;
using Warcrown.Sim.World;

namespace Warcrown.Buildings;

public partial class BuildingView
{
    private static readonly Color Soil = new("72543b");
    private static readonly Color Paving = new("81796b");
    private static readonly Color Soot = new("271e23");
    private static readonly Color Beam = new("60402d");
    private static readonly Color Sunlit = new("ba8953");
    private static readonly Color Lantern = new("ffce70");
    private bool Keep => _building.Type.IsCapital || _building.Type.IsCitadel;
    private bool Burning => _building.IsComplete && _building.Health < _building.MaxHealth * 0.32f;

    // Draw once with the building, under its sprite. Never paint a path across water or trees.
    private void DrawYard(float half)
    {
        DrawSetTransform(new Vector2(0, -4), 0, new Vector2(1, 0.34f));
        _match.Disc.Draw(this, Vector2.Zero, half + 6, Soot with { A = 0.24f });
        _match.Disc.Draw(this, Vector2.Zero, half, Soot with { A = 0.38f });
        DrawSetTransform(Vector2.Zero);

        if (!_building.IsComplete)
            return;

        var map = _match.Sim.Map;

        bool Open(float dx, float dy)
        {
            var p = (Position + new Vector2(dx, dy)) / SimConvert.TileSize;
            var cell = new Cell(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y));
            return map.InBounds(cell) && map.GetTerrain(cell) == Terrain.Grass;
        }

        int reach = Keep ? 52 + CapitalStage * 12 : 28;

        for (int y = 0; y < reach; y += 4)
        {
            float bend = Mathf.Round(9 * Mathf.Sin(y * 0.08f) * y / reach);
            if (!Open(bend, y + 2))
                break;

            float width = 8 + half * 0.85f * Mathf.Exp(-y / 10f);
            float fade = 1f - y / (float)reach;

            for (float x = bend - width; x < bend + width; x += 6)
            {
                if (!Open(x, y + 2))
                    continue;

                float variation = Mathf.Sin(17 * x + 7 * y);
                var p = new Vector2(x, y).Round();
                DrawRect(new Rect2(p, new Vector2(7, 5)), Soil with { A = fade * 0.54f });

                if (Keep && y < 8 + 14 * (CapitalStage - 1))
                {
                    p.X += y % 8 == 0 ? 2 : 0;
                    DrawRect(new Rect2(p, new Vector2(6, 4)), Soot with { A = fade * 0.55f });
                    DrawRect(new Rect2(p, new Vector2(5, 3)), Paving.Lightened(0.13f + variation * 0.12f) with { A = fade });
                }
                else
                    DrawRect(new Rect2(p, new Vector2(4, 2)), Sunlit with { A = fade * (0.25f + variation * 0.14f) });
            }
        }

        if (Keep || _building.Type.Id == "barracks")
        {
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * (half + 6);
                if (!Open(x, 2))
                    continue;

                if (Keep)
                {
                    DrawGateLantern(x);
                    continue;
                }

                for (int y = -14; y <= 2; y += 8)
                {
                    DrawRect(new Rect2(x - 2, y - 9, 4, 11), Beam);
                    DrawRect(new Rect2(x - 2, y - 9, 3, 2), Sunlit);
                    if (y < 2)
                        DrawRect(new Rect2(x - 1, y - 5, 2, 8), Sunlit);
                }
            }
        }

        if (_building.Type.Id == "barracks")
        {
            for (int i = 0; i < 2; i++)
            {
                float x = 12 + i * 10;
                DrawRect(new Rect2(x, -6, 10, 10), Soot);
                DrawRect(new Rect2(x + 1, -5, 8, 8), Beam);
                DrawLine(new Vector2(x + 1, 2), new Vector2(x + 8, -5), Sunlit, 1);
                DrawRect(new Rect2(x, -6, 10, 2), Sunlit);
            }

            for (int i = 0; i < 3; i++)
            {
                float x = -26 + i * 5;
                DrawRect(new Rect2(x, -12, 2, 16), Beam);
                DrawRect(new Rect2(x - 1, -15, 4, 5), new Color("b4bcc8"));
            }

            DrawRect(new Rect2(-28, -5, 16, 3), Sunlit);
        }

        if (_building.Type.IsMine && Open(0, 12))
        {
            for (int i = 0; i < 4; i++)
                DrawRect(new Rect2(-8, i * 4, 16, 2), Beam);
            foreach (int x in new[] { -5, 5 })
                DrawRect(new Rect2(x, 0, 2, 15), Paving);

            for (int i = 0; i < 14; i++)
            {
                float x = 12 + i * 7 % 17, y = 7 - i * 5 % 9;
                DrawRect(new Rect2(x, y, 5, 4), Soot);
                DrawRect(new Rect2(x, y, 4, 3), i % 4 == 0 ? Sunlit : Paving);
            }
        }
    }

    private void DrawGateLantern(float x)
    {
        DrawRect(new Rect2(x - 2, -14, 4, 15), Soot);
        DrawRect(new Rect2(x - 1, -13, 2, 13), Beam);
        DrawRect(new Rect2(x - 1, -11, 1, 9), Sunlit);
        DrawRect(new Rect2(x - 4, -2, 8, 3), Soot);
        DrawRect(new Rect2(x - 3, -2, 6, 2), Paving);
        DrawRect(new Rect2(x - 1, -26, 2, 3), Sunlit);
        DrawRect(new Rect2(x - 3, -24, 6, 2), Soot);
        DrawRect(new Rect2(x - 5, -22, 10, 2), Soot);
        DrawRect(new Rect2(x - 4, -20, 8, 8), Soot);
        DrawRect(new Rect2(x - 3, -20, 6, 6), new Color("dc7933"));
        DrawRect(new Rect2(x - 2, -20, 4, 5), Lantern);
        DrawRect(new Rect2(x - 1, -19, 2, 3), new Color("fff3b3"));
        DrawRect(new Rect2(x - 3, -13, 6, 1), Sunlit);
    }

    private void DrawFire()
    {
        var source = _fractures.Count >= 3 ? _fractures[2].Origin :
            new Vector2(-FrameWidth * 0.22f, -SpriteHeight * 0.4f);
        source += _body.Position;

        var glow = _match.Lit(new Color("ff802b"));
        _smoke.DrawTextureRect(_haloTexture, new Rect2(source - new Vector2(15, 20), new Vector2(30, 30)),
            false, glow with { A = 0.35f + 0.09f * Mathf.Sin(_time * 17) });

        for (int i = 0; i < 7; i++)
        {
            float t = (_time * 1.5f + i * 0.23f) % 1;
            var p = source + Vector2.Right * (i % 3 - 1) * 3;
            var flame = glow.Lerp(_match.Lit(Lantern), 1 - t);
            var tip = p + _match.Wind * (t * t * 0.45f) + new Vector2(Mathf.Sin(i + 8 * t) * 2, -17 * t);
            var size = new Vector2(4 - 3 * t, 7 - 5 * t).Round();
            _smoke.DrawRect(new Rect2((tip - size / 2).Round(), size), flame with { A = 1 - t * t });

            var haze = p + _match.Wind * t + Vector2.Up * (12 + t * 32);
            float radius = 7 + 11 * t;
            _smoke.DrawTextureRect(_haloTexture, new Rect2(haze - Vector2.One * radius, Vector2.One * (radius * 2)),
                false, Soot with { A = 0.58f * (1 - t) });
        }
    }
}
