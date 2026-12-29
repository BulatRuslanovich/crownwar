using System;
using Godot;

namespace Warcrown.World;

/// <summary>One white disc per match so repeated circles can be batched as tinted quads.</summary>
public sealed class DiscTexture : IDisposable
{
    private readonly ImageTexture _texture;

    internal Texture2D Texture => _texture;

    public DiscTexture()
    {
        const int radius = 64;
        using var image = Image.CreateEmpty(radius * 2, radius * 2, false, Image.Format.Rgba8);

        for (int y = 0; y < radius * 2; y++)
        {
            for (int x = 0; x < radius * 2; x++)
            {
                var offset = new Vector2(x + 0.5f - radius, y + 0.5f - radius);
                image.SetPixel(x, y, offset.LengthSquared() <= radius * radius ? Colors.White : Colors.Transparent);
            }
        }

        image.GenerateMipmaps();
        _texture = ImageTexture.CreateFromImage(image);
    }

    public void Draw(CanvasItem canvas, Vector2 center, float radius, Color color)
    {
        var extent = Vector2.One * radius;
        canvas.DrawTextureRect(_texture, new Rect2(center - extent, extent * 2), false, color);
    }

    public void Dispose() => _texture.Dispose();
}
