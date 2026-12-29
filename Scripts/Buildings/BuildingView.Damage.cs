using System.Collections.Generic;
using Godot;

namespace Warcrown.Buildings;

public partial class BuildingView
{
    // One trace per section of lost health. Its pixels remain fixed as more of the trace is revealed.
    private readonly record struct FracturePixel(Vector2 Point, float At, bool Wide, bool Rim);
    private sealed record Fracture(Vector2 Origin, List<FracturePixel> Pixels);

    private Node2D? _damageLayer;
    private readonly List<Fracture> _fractures = new(4);
    private float _damageShown;
    private Vector2? _lastImpact;
    private Vector2 _chipOrigin;
    private float _chipTime;
    private const float ChipDuration = 0.46f;
    private static readonly Color Split = new("170f1c");
    private static readonly Color Lip = new(0.94f, 0.78f, 0.55f, 0.63f);

    private void ResetDamage()
    {
        _fractures.Clear();
        _chipTime = _damageShown = 0;
        _lastImpact = null;
        _damageLayer?.QueueRedraw();
    }

    private void UpdateDamage(float dt)
    {
        var impact = _lastImpact;
        _lastImpact = null;

        float loss = _building.IsComplete ? 1f - (float)_building.Health / _building.MaxHealth : 0f;
        float target = Mathf.Clamp((loss - 0.1f) * 4.5f, 0f, 4f);
        if (target == _damageShown && _chipTime <= 0)
            return;

        if (_damageLayer == null)
        {
            // Child of the body: follows its shudder and scale, under banners and lit windows.
            _damageLayer = new Node2D { Name = "WallDamage" };
            _damageLayer.Draw += DrawDamage;
            _body.AddChild(_damageLayer);
        }

        int needed = Mathf.CeilToInt(target);

        while (_fractures.Count < needed)
            _fractures.Add(MakeFracture(_fractures.Count, impact));

        // A newly revealed building or a different sprite starts at its current condition.
        if (_damageShown == 0 && !impact.HasValue)
            _damageShown = target;

        int previous = Mathf.CeilToInt(_damageShown);
        _damageShown = Mathf.MoveToward(_damageShown, target, dt * (target > _damageShown ? 4.6f : 2.8f));
        _chipTime = Mathf.Max(0, _chipTime - dt);

        if (_damageShown > previous)
        {
            _chipOrigin = _fractures[previous].Origin;
            _chipTime = ChipDuration;
        }

        int keep = Mathf.Max(needed, Mathf.CeilToInt(_damageShown));
        if (keep < _fractures.Count)
            _fractures.RemoveRange(keep, _fractures.Count - keep);

        _damageLayer.QueueRedraw();
    }

    private Fracture MakeFracture(int index, Vector2? impact)
    {
        var rng = new System.Random(unchecked(_building.Id * 7919 + index * 487));
        int width = (int)FrameWidth, height = (int)SpriteHeight;
        int side = (_building.Id + index) % 2 == 0 ? -1 : 1;
        var origin = new Vector2(side * width * (index < 2 ? 0.24f : 0.17f),
            -height * (index < 2 ? 0.21f : 0.4f)) + new Vector2(rng.Next(-3, 4), rng.Next(-3, 4));

        if (impact is { } hit)
        {
            // Project the footprint impact onto the facade. Repeated hits fan out from the first split.
            if (index == 0)
                origin = new Vector2(Mathf.Clamp(hit.X, -width * 0.24f, width * 0.24f),
                    Mathf.Clamp(hit.Y, -height * 0.23f, -height * 0.15f));
            else if (index == 1 && Mathf.Abs(_fractures[0].Origin.X) > width * 0.12f)
                origin.X = -_fractures[0].Origin.X * 0.8f;
        }

        origin = origin.Round();

        var pixels = new List<FracturePixel>(40);

        bool Solid(Vector2 p)
        {
            int x = (int)p.X + width / 2, y = (int)p.Y + height;
            return x > 0 && x < width - 1 && y > 0 && y < height - 2 && _body.IsPixelOpaque(p);
        }

        // Narrow towers and open timber frames have air on either side of the footprint.
        while (!Solid(origin) && Mathf.Abs(origin.X) > 1)
            origin.X -= Mathf.Sign(origin.X);

        int length = Mathf.Clamp(height / 4, 14, 26);
        int lean = origin.X < 0 ? 1 : -1;

        void Branch(Vector2 start, int dx, int dy, int count, int delay, bool main)
        {
            var p = start;
            int drift = dx;

            for (int i = 0; i < count; i++)
            {
                if (i % 3 == 0)
                    drift = i > 0 && rng.Next(3) == 0 ? -dx : dx;

                // Short runs along a joint alternate with steeper runs through the next course.
                bool along = main ? i % 6 is 2 or 3 : i % 5 is 1 or 2 or 3;
                p.X += along || rng.Next(3) == 0 ? drift : 0;
                p.Y += along ? 0 : dy;

                bool wide = main && i < count / 3;

                if (Solid(p))
                    pixels.Add(new FracturePixel(p, (delay + i + 1f) / length,
                        wide && Solid(p + Vector2.Left), i % 3 != 1 && Solid(p + Vector2.Right)));

                if (main && i == count / 5)
                    Branch(p, -dx, dy, count / 2, i + 1, false);
            }
        }

        if (Solid(origin))
            pixels.Add(new FracturePixel(origin, 0f, Solid(origin + Vector2.Left), Solid(origin + Vector2.Right)));

        Branch(origin, lean, 1, length, 0, true);
        Branch(origin, -lean, -1, length / 2, 1, false);
        Branch(origin, lean, -1, length / 3, 2, false);

        return new Fracture(origin, pixels);
    }

    private void DrawDamage()
    {
        var layer = _damageLayer!;

        for (int i = 0; i < _fractures.Count; i++)
        {
            float growth = _damageShown - i;
            if (growth <= 0)
                break;

            foreach (var pixel in _fractures[i].Pixels)
            {
                if (pixel.At > growth)
                    continue;

                if (pixel.Rim)
                    layer.DrawRect(new Rect2(pixel.Point + Vector2.Right, Vector2.One), Lip);

                int extra = pixel.Wide && growth > 0.5f ? 1 : 0;
                layer.DrawRect(new Rect2(pixel.Point + Vector2.Left * extra, new Vector2(1 + extra, 1)), Split);
            }
        }

        if (_chipTime <= 0 || _match.Camera.ZoomLevel < 0.75f)
            return;

        float t = 1 - _chipTime / ChipDuration;

        for (int i = 0; i < 5; i++)
        {
            var p = _chipOrigin + new Vector2((i - 2) * 9 * t, 49 * t * t - (12 + i * 7 % 17) * t);
            if (p.Y > 0)
                continue;

            float size = i % 2 == 0 ? 2 : 1;
            var colour = i % 2 == 0 ? Paving : Sunlit;
            layer.DrawRect(new Rect2(p.Round(), new Vector2(size, size)), colour with { A = 1 - t * t });
        }
    }
}
