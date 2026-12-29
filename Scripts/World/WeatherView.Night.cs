using Godot;
using Warcrown.Core;
using Warcrown.Sim.World;

namespace Warcrown.World;

public partial class WeatherView
{
    private Units.UnitsView _units = null!;
    private Texture2D _haze = null!;

    // Sampled by the same visible landscape patches as wildlife. No extra scan over the map.
    private void DrawMoonlight(Vector2 at, float time, uint hash)
    {
        float night = _match.NightAmount;
        float drift = 12f * Mathf.Sin(time * 0.41f);
        var mist = _match.Lit(new Color(0.7f, 0.8f, 1, night * (0.13f + Mathf.Cos(time * 0.6f) * 0.04f)));
        DrawTextureRect(_haze, new Rect2(at + new Vector2(drift - 58, -16), new Vector2(116, 28)), false, mist);

        if ((hash & 1) != 0)
            return;

        var silver = _match.Lit(new Color("bddef5"));
        DrawTextureRect(_haze, new Rect2(at - new Vector2(13, 30), new Vector2(26, 60)), false, silver with { A = 0.24f * night });

        for (int i = 0; i < 7; i++)
        {
            float wave = time * 1.7f + 2.4f * i;
            float width = Mathf.Round(8 + 5 * Mathf.Cos(wave));
            var p = (at + new Vector2(4 * Mathf.Sin(wave) - width * 0.5f, (i - 3) * 4 + Mathf.Sin(wave))).Round();
            DrawRect(new Rect2(p, new Vector2(width, 1)), silver with { A = (0.42f + 0.24f * Mathf.Sin(wave)) * night });
        }
    }

    private void DrawFireflies(Vector2 at, float t)
    {
        for (int i = 0; i < 4; i++)
        {
            float f = t + i * 7.7f;
            float shine = Mathf.Max(0, Mathf.Sin(f * 1.37f));
            var p = (at + new Vector2(Mathf.Sin(f * 1.07f) * 23, Mathf.Cos(f * 0.79f) * 13 - i * 3)).Round();
            if (shine <= 0.05f || !_match.Fog.IsVisible(new Cell(Mathf.FloorToInt(p.X / SimConvert.TileSize), Mathf.FloorToInt(p.Y / SimConvert.TileSize))))
                continue;

            var glow = _match.Lit(FireflyColor) with { A = shine * _match.NightAmount };
            DrawTextureRect(_haze, new Rect2(p - Vector2.One * 7, Vector2.One * 14), false, glow with { A = glow.A * 0.48f });
            DrawRect(new Rect2(p, new Vector2(2, 2)), glow);
        }
    }

    private void DrawTorches()
    {
        // Views is already culled for screen bounds and fog. Keep large fights readable.
        int remaining = 20;

        foreach (var view in _units.Views)
        {
            var unit = view.Unit;
            bool wagon = unit.Type.Id == "caravan";
            if (!wagon && (unit.Id % 6 != 0 || unit.Type.Id is not ("infantry" or "spearman" or "guard" or "engineer" or "heavy")))
                continue;

            float t = _time * 9 + unit.Id;
            float side = view.FacingLeft ? -1 : 1;
            var p = view.Feet + view.SpriteOffset + new Vector2(side * 10, wagon ? -13 : -21);
            float strength = _match.NightAmount * (0.85f + 0.12f * Mathf.Sin(t) * Mathf.Cos(t * 0.7f));
            DrawTextureRect(_haze, new Rect2(p - new Vector2(29, 21), new Vector2(58, 56)), false,
                _match.Lit(new Color(1f, 0.48f, 0.08f, 0.32f * strength)));

            if (!wagon)
                DrawLine(p + new Vector2(-4 * side, 9), p, new Color(0.28f, 0.17f, 0.08f, strength), 1.6f);

            DrawRect(new Rect2(p - Vector2.One * 1.5f, new Vector2(3, 4)), _match.Lit(new Color(1, 0.43f, 0.07f, strength)));

            var tip = (p + new Vector2(Mathf.Sin(t) - 1, -3 - Mathf.Cos(t))).Round();
            DrawRect(new Rect2(tip, new Vector2(2, 3)), _match.Lit(new Color(1, 0.91f, 0.46f, strength)));

            if (--remaining == 0)
                break;
        }
    }
}
