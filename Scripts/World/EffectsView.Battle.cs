using Godot;
using Warcrown.Core;
using Warcrown.Sim.Core;
using Warcrown.Sim.World;

namespace Warcrown.World;

public partial class EffectsView
{
    // Keep an entire formation hitting one target from burying it in identical flashes and splinters.
    private readonly System.Collections.Generic.Dictionary<Vector2I, int> _strikes = new();

    private bool ShowStrike(Vector2 at)
    {
        var cell = (Vector2I)(at / SimConvert.TileSize);
        int tick = _match.Sim.Tick;
        if (_strikes.TryGetValue(cell, out int last) && tick - last < Simulation.TicksPerSecond / 10)
            return false;

        _strikes[cell] = tick;

        return true;
    }

    public void HoofDust(Vector2 position, Vector2 step)
    {
        if (_effects.Count >= 240)
            return;

        var cell = Cell.FromPosition(SimConvert.ToSim(position));
        if (!_match.Sim.Map.InBounds(cell))
            return;

        var terrain = _match.Sim.Map.GetTerrain(cell);
        if (terrain is Terrain.Bridge or Terrain.Water)
            return;

        var color = terrain == Terrain.Road ? DustColor : _match.BiomeAt(cell) switch
        {
            Biome.Winter => new Color("e1f3fc"),
            Biome.Desert => new Color("efc685"),
            _ => new Color("c4b183"),
        };
        Add(Kind.Hoof, position, 0.52f, step.Angle(), color);
    }

    private void DrawHoof(Effect e, float t, EffectRandom rng)
    {
        var back = -Vector2.Right.Rotated(e.Size);
        var origin = e.Position + back * 6;

        for (int i = 0; i < 4; i++)
        {
            var drift = back.Rotated((rng.NextSingle() - 0.5f) * 1.5f) * (8 + 14 * rng.NextSingle());
            var p = origin + drift * (t * (2 - t)) + (_match.Wind * 0.45f + Vector2.Up * (10 + i * 4)) * e.Age;
            float radius = 2 + t * (2 + i);
            _match.Disc.Draw(this, p.Round(), radius, e.Color with { A = 0.48f * (1 - t) });
        }
    }

    private const float ArrowSettleSeconds = 0.26f;

    private void StickArrow(AttackLanded shot)
    {
        // Only a visible shooter supplies a direction. A hidden shooter leaves a neutral upright shaft.
        float lean = 0;

        if (_match.Sim.GetUnit(shot.AttackerId) is { } unit && !_match.IsHidden(unit))
            lean = unit.Position.X - shot.Position.X;
        else if (_match.Sim.GetBuilding(shot.AttackerId) is { } tower && !_match.IsHidden(tower))
            lean = tower.Position.X - shot.Position.X;

        Add(Kind.Arrow, SimConvert.ToWorld(shot.Position), 12f, Mathf.Clamp(lean * 0.2f, -0.75f, 0.75f), WoodChip);
    }

    private void DrawArrow(Effect e, EffectRandom rng)
    {
        float alpha = Mathf.Min(1, (e.Duration - e.Age) / 2);
        var point = e.Position + new Vector2(rng.Next(17) - 8, rng.Next(11) - 5);
        float settle = Mathf.Min(1, e.Age / ArrowSettleSeconds);
        float wobble = 0.35f * (1 - settle) * Mathf.Sin(settle * 19);
        var tail = point + Vector2.Up.Rotated(e.Size + wobble + rng.NextSingle() * 0.4f - 0.2f) * 11;
        DrawLine(point, point + Vector2.Right * 6, Colors.Black with { A = 0.36f * alpha }, 1);
        DrawLine(point, tail, new Color("473122") with { A = alpha }, 1.6f);
        DrawLine(tail, tail.Lerp(point, 0.3f), SparkColor with { A = alpha }, 2);
    }

    private void DrawSlash(Effect e, float t)
    {
        // Alternate the swing and taper the trail towards its tail.
        float side = (e.Seed & 1) == 0 ? 1 : -1;
        float angle = e.Size + side * (1.45f * t - 0.12f);
        var blade = _match.Lit(e.Color);

        for (int i = 0; i < 3; i++)
        {
            float a = angle - side * i * 0.5f;
            DrawArc(e.Position, 18 - i, a - side * 0.51f, a, 5, blade with { A = (1 - t) * (0.95f - 0.27f * i) }, 3 - i);
        }
    }

    // One opening collision per patch of battlefield. Sustained contact only produces ordinary weapon sparks.
    private readonly System.Collections.Generic.Dictionary<Vector2I, int> _contact = new();

    private void ClashAt(Vector2 at)
    {
        if (_match.Camera.ZoomLevel < 0.75f)
            return;

        var patch = (Vector2I)(at / 120f);
        int tick = _match.Sim.Tick;
        if (!_contact.TryGetValue(patch, out int last) || tick - last > Simulation.TicksPerSecond * 3)
            Add(Kind.Clash, at, 0.38f, 18f, new Color("ffdf91"));

        _contact[patch] = tick;
    }

    private void DrawMetal(Effect e, float t, EffectRandom rng)
    {
        bool clang = e.Kind == Kind.Clash;
        Color shine = _match.Lit(e.Color) with { A = 1 - t };
        var hot = _match.Lit(Colors.White) with { A = 1 - t };

        if (t < 0.45f)
        {
            float flash = (1 - t / 0.45f) * (clang ? 10 : 6);
            DrawLine(e.Position - Vector2.Right * flash, e.Position + Vector2.Right * flash, hot, 2);
            DrawLine(e.Position - Vector2.Up * flash, e.Position + Vector2.Up * flash, hot, 2);
        }

        if (clang)
        {
            for (int i = 0; i < 2; i++)
            {
                float a = rng.NextSingle() * Mathf.Tau + i * Mathf.Pi;
                DrawArc(e.Position, 6 + 19 * t, a, a + 1.8f, 10, shine, 1.5f);
            }
        }
        else
        {
            // The broken shaft skips sideways, away from the contact point.
            float side = e.Seed % 2 == 0 ? 1f : -1f;
            Vector2 point = e.Position + new Vector2(side * 20 * t, -14 * Mathf.Sin(t * Mathf.Pi) + 10 * t);
            DrawLine(point, point + Vector2.Right.Rotated(side * (t * 6 + 1)) * 8, shine, 1.5f);
        }

        for (int i = 0; i < (clang ? 9 : 4); i++)
        {
            var axis = Vector2.Up.Rotated((rng.NextSingle() - 0.5f) * 3.8f);
            var point = e.Position + axis * (9 + 25 * rng.NextSingle()) * t + Vector2.Down * 21 * t * t;
            var tip = (point + axis * 7 * (1 - t)).Round();
            DrawLine(point.Round(), tip, shine, 1.5f);
            DrawRect(new Rect2(tip, Vector2.One * 2), hot);
        }
    }

    private void DrawBanner(Effect e, float t)
    {
        // A brief raising of the new colours over the fort, independent of the permanent flag in its sprite.
        float lift = Mathf.SmoothStep(0f, 0.62f, t);
        float alpha = 1f - Mathf.SmoothStep(0.7f, 1, t);
        Vector2 top = e.Position - Vector2.Down * (8 + 32 * lift);
        DrawLine(e.Position, top, _match.Lit(SparkColor) with { A = alpha }, 2f);

        var cloth = _match.Lit(e.Color.Lightened(0.12f)) with { A = alpha };

        for (int x = 0; x < 24; x++)
        {
            float y = Mathf.Round(2 * Mathf.Sin(0.36f * x - 13 * t));
            Vector2 a = top + new Vector2(x, y);
            DrawRect(new Rect2(a, new Vector2(1, x > 18 ? 31 - x : 13)), cloth);
            DrawRect(new Rect2(a, new Vector2(1, 1)), _match.Lit(SparkColor) with { A = alpha });
        }

        for (int i = 0; i < 10; i++)
        {
            Vector2 p = top + Vector2.Right.Rotated(i * 2.4f + t) * (8 + 21 * t);
            DrawRect(new Rect2(p.Round(), Vector2.One * 2), _match.Lit(SparkColor) with { A = alpha });
        }
    }

    private void DrawDragonFall(Effect e, EffectRandom rng)
    {
        float fall = Mathf.Min(1, e.Age / FallSeconds);
        var center = e.Position + Vector2.Up * (10 + 40 * (1 - fall * fall));

        for (int i = 0; i < 14; i++)
        {
            float phase = rng.NextSingle();
            var point = center + new Vector2((rng.NextSingle() - 0.5f) * 44, -phase * 32 * fall);
            DrawRect(new Rect2(point.Round(), Vector2.One * (2 + i % 3)),
                _match.Lit(i % 2 == 0 ? e.Color : SparkColor) with { A = 1f - e.Age / e.Duration });
        }

        if (e.Age < FallSeconds)
            return;

        float t = (e.Age - FallSeconds) / (e.Duration - FallSeconds);
        DrawSetTransform(e.Position, 0, new Vector2(1, 0.45f));
        DrawArc(Vector2.Zero, 12 + 36 * t, 0, Mathf.Tau, 32, _match.Lit(e.Color) with { A = 0.75f * (1 - t) }, 3f);

        for (int i = 0; i < 16; i++)
        {
            var p = Vector2.Right.Rotated(i * Mathf.Tau / 16) * (14 + 31 * t);
            DrawRect(new Rect2(p.Round(), Vector2.One * 6), DustColor with { A = 0.65f * (1 - t) });
        }

        DrawSetTransform(Vector2.Zero);
    }
}
