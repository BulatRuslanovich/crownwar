using System;
using System.Collections.Generic;
using Godot;
using Warcrown.World;

namespace Warcrown.Units;

/// <summary>One texture per team and sheet. Match teardown releases the textures and their CPU copies.</summary>
public sealed class UnitSheets : IDisposable
{
    private readonly Dictionary<(Color, bool), ImageTexture> _byColor = new();
    private readonly Dictionary<bool, Source> _sources = new();
    private readonly Dictionary<ArtLayout.UnitArt, float> _heights = new();

    public Texture2D For(Color team, bool big = false)
    {
        if (_byColor.TryGetValue((team, big), out var texture))
            return texture;

        if (!_sources.TryGetValue(big, out var source))
            _sources[big] = source = new Source(big);

        using var image = source.Bake(team);
        MeasureHeights(image, big);
        image.GenerateMipmaps();

        texture = ImageTexture.CreateFromImage(image);
        _byColor[(team, big)] = texture;

        return texture;
    }

    /// <summary>Distance from feet to head, measured before uploading the sheet to the GPU.</summary>
    public float HeightOf(ArtLayout.UnitArt art) => _heights[art];

    private void MeasureHeights(Image image, bool big)
    {
        var first = new ArtLayout.UnitArt(big, 0);
        if (_heights.ContainsKey(first))
            return;

        for (int row = 0; row < first.Rows; row++)
        {
            var art = new ArtLayout.UnitArt(big, row);
            _heights[art] = MeasureHeight(image, art);
        }
    }

    private static int MeasureHeight(Image image, ArtLayout.UnitArt art)
    {
        // Four adjacent pixels pick up a helmet while ignoring a spear tip.
        int left = ArtLayout.FrameIdle * art.CellWidth;
        int top = art.Row * art.CellHeight;

        for (int y = 0; y < art.CellHeight; y++)
        {
            int run = 0;

            for (int x = 0; x < art.CellWidth; x++)
            {
                run = image.GetPixel(left + x, top + y).A > 0.5f ? run + 1 : 0;
                if (run == 4)
                    return art.Feet.Y - y;
            }
        }

        return 0;
    }

    private sealed class Source
    {
        private readonly List<(int X, int Y, Color Mask)> _tinted = new();
        public Image Body { get; }

        public Source(bool big)
        {
            Body = Load(Sprites.Units(big));
            using var mask = Load(Sprites.Units(big, "_team"));

            // Scan the mask once in managed memory. Most of a sheet is transparent or untinted.
            var pixels = mask.GetData();
            int width = mask.GetWidth();

            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] == 0)
                    continue;

                int x = i / 4 % width;
                int y = i / 4 / width;
                _tinted.Add((x, y, mask.GetPixel(x, y)));
            }
        }

        public Image Bake(Color team)
        {
            var image = (Image)Body.Duplicate();

            foreach (var (x, y, mask) in _tinted)
            {
                var color = new Color(team.R * mask.R, team.G * mask.G, team.B * mask.B);

                if (mask.A < 1f)
                    color = Body.GetPixel(x, y).Blend(color with { A = mask.A });

                image.SetPixel(x, y, color);
            }

            return image;
        }

        private static Image Load(string path)
        {
            var image = GD.Load<Texture2D>(path).GetImage();

            if (image.IsCompressed())
                image.Decompress();

            image.ClearMipmaps();
            image.Convert(Image.Format.Rgba8);

            return image;
        }
    }

    public void Dispose()
    {
        foreach (var texture in _byColor.Values)
            texture.Dispose();

        foreach (var source in _sources.Values)
            source.Body.Dispose();

        _byColor.Clear();
        _sources.Clear();
        _heights.Clear();
    }
}
