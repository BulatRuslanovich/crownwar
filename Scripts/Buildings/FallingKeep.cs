using Godot;
using Warcrown.Core;

namespace Warcrown.Buildings;

/// <summary>A snapshot survives the removal of the building for a moment. Flanking towers fall first,
/// then the keep. Cropping at the ground leaves room for troops to walk through the rubble.</summary>
public partial class FallingKeep : Node2D
{
    private Texture2D _stone = null!, _banners = null!;
    private Color _owner;
    private Vector2 _size;
    private int _frame;
    private float _age;

    public void Begin(BuildingView view)
    {
        (_stone, _banners, _frame, _size) = view.Picture;
        _owner = FactionColors.Get(view.Building.FactionId);
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;

        if (_age > 1.45f)
            QueueFree();
        else
            QueueRedraw();
    }

    public override void _Draw()
    {
        int side = (int)(_size.X * 0.29f);
        Piece(0, side, 0, -1);
        Piece(_size.X - side, side, 0.21f, 1);
        Piece(side, _size.X - side * 2, 0.43f, 0);
    }

    private void Piece(float x, float width, float delay, int side)
    {
        float t = Mathf.Clamp((_age - delay) / 0.88f, 0f, 1f);
        float height = Mathf.Round(_size.Y * (1f - t * t));
        if (height <= 0)
            return;

        float sway = Mathf.Round(2 * Mathf.Sin(_age * 54) + side * t * 9);
        var area = new Rect2(x + sway - _size.X / 2, -height, width, height);
        var source = new Rect2(_frame * _size.X + x, 0, width, height);
        var ash = Colors.White.Lerp(new Color("645349"), t * 0.85f);
        DrawTextureRectRegion(_stone, area, source, ash);
        DrawTextureRectRegion(_banners, area, source, _owner * ash);

        if (t <= 0)
            return;

        for (int i = 0; i < 8; i++)
        {
            float drift = (i * 3.7f + t * 2) % 1;
            var point = new Vector2(area.Position.X + i * width / 8 + side * 5 * t, -drift * 28);
            DrawRect(new Rect2(point.Round(), Vector2.One * (4 + i % 5)),
                new Color(0.76f, 0.67f, 0.54f, 0.68f * (1 - drift)));
        }
    }
}
