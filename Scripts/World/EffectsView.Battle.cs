using Godot;
using Warcrown.Core;
using Warcrown.Sim.Core;

namespace Warcrown.World;

public partial class EffectsView
{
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
            var point = e.Position + axis * (8 + 22 * rng.NextSingle()) * t + Vector2.Down * 15 * t * t;
            DrawLine(point.Round(), (point + axis * 5 * (1 - t)).Round(), shine, 1.5f);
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
