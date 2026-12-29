using Godot;
using Warcrown.World;

namespace Warcrown.UI;

/// <summary>
/// Small textures for the interface, made from the game sprites: a unit's idle frame or a building,
/// with the team mask tinted in the owner's colour, and a coin for gold. Textures are reference-counted
/// and owned by the controls showing them, so nothing is cached statically (that would outlive the engine).
/// </summary>
public static class Icons
{
    public enum Symbol { Heart, Medal, Sun, Moon, Hammer, Flag, Sword, Heal, Boot, Dice, Book, Gear, Shield, Copy }

    public static Texture2D Glyph(Symbol symbol)
    {
        string[] pixels = symbol switch
        {
            Symbol.Copy => new[] { "++++++...", "+....+...", "+..######", "+..#....#", "+..#....#", "+..#....#", "+++#....#", "...#....#", "...######" },
            Symbol.Dice => new[] { ".+++++++.", "+#######+", "+#..##.##", "+#..#####", "+###.####", "+#####..#", "+#.###..#", "+########", ".#######." },
            Symbol.Book => new[] { ".........", ".++...++.", "++++.++++", "+##+#+##+", "+##+#+##+", "+##+#+##+", "++++#++++", "...###...", "........." },
            Symbol.Gear => new[] { "...+++...", ".+.###.+.", ".++###++.", "++#...##+", "+##...###", "+##...###", ".#######.", ".#.###.#.", "...###..." },
            Symbol.Shield => new[] { "....+....", ".+++++++.", ".+##+###.", ".+##+###.", ".+##+###.", "..+#+##..", "..+#+##..", "...++#...", "....#...." },
            Symbol.Sword => new[] { ".......++", "......++#", ".....++#.", "....++#..", ".#.++#...", "..###....", "..##.....", ".#..#....", "+........" },
            Symbol.Heal => new[] { ".........", "...+++...", "...###...", ".++#####.", ".#######.", ".#######.", "...###...", "...###...", "........." },
            Symbol.Boot => new[] { ".+++++...", "..###....", "..###....", "..###....", "..###....", "..####...", "..##++##.", "..#######", "..##.####" },
            Symbol.Heart => new[] { ".........", ".###.###.", "#++####+#", "#+#######", "#########", ".#######.", "..#####..", "...###...", "....#...." },
            Symbol.Medal => new[] { ".##...##.", ".###.###.", "..#####..", "....+....", "..+###+..", "..#+###..", "..#####..", "..+###+..", "....+...." },
            Symbol.Sun => new[] { "....#....", ".#.....#.", "...###...", "..#++##..", "#.#+###.#", "..#####..", "...###...", ".#.....#.", "....#...." },
            Symbol.Moon => new[] { "...###...", "..##.....", ".#+#.....", ".##....+.", ".###.....", ".####...#", "..######.", "...####..", "........." },
            Symbol.Hammer => new[] { "....++...", "...++++..", "..+..###.", "....##.##", "...##...#", "..##.....", ".##......", "##.......", "#........" },
            _ => new[] { ".+.......", ".####....", ".#.#####.", ".#.####..", ".#.#####.", ".#.......", ".#.......", ".#.......", "###......" },
        };
        var ink = symbol switch
        {
            Symbol.Heart => new Color("dc6351"),
            Symbol.Moon => UiPalette.Night,
            Symbol.Sword => new Color("9eb6cd"),
            Symbol.Heal => UiPalette.Friendly,
            _ => new Color("deb264"),
        };
        using var image = Image.CreateEmpty(9, 9, false, Image.Format.Rgba8);

        for (int y = 0; y < 9; y++)
            for (int x = 0; x < 9; x++)
                if (pixels[y][x] != '.')
                    image.SetPixel(x, y, pixels[y][x] == '+' ? new Color("fff1bb") : ink);

        return Scaled(image, 2);
    }

    /// <summary>A head-and-shoulders crop for soldiers, full silhouette for beasts and siege engines.</summary>
    public static Texture2D Portrait(string id, Color team)
    {
        using var source = UnitImage(id, team);
        int side = id is "infantry" or "archer" or "heavy" or "monk" or "crossbowman" or "warlord"
            ? Mathf.Min(23, source.GetHeight()) : Mathf.Max(source.GetWidth(), source.GetHeight());
        var crop = new Rect2I((source.GetWidth() - side) / 2, 0, side, side)
            .Intersection(new Rect2I(Vector2I.Zero, source.GetSize()));
        using var bust = source.GetRegion(crop);
        bust.Resize(42 * crop.Size.X / side, 42 * crop.Size.Y / side, Image.Interpolation.Nearest);

        using var image = Image.CreateEmpty(46, 46, false, Image.Format.Rgba8);
        image.Fill(new Color("ae884d"));

        for (int y = 1; y < 45; y++)
            image.FillRect(new Rect2I(1, y, 44, 1), new Color("131821").Lerp(team, y / 98f));

        image.BlendRect(bust, new Rect2I(Vector2I.Zero, bust.GetSize()), (image.GetSize() - bust.GetSize()) / 2);

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// The unit's standing frame, <paramref name="scale"/> times its size (a big beast shrunk to a soldier's height
    /// first, so every unit icon is about as tall).
    /// </summary>
    public static Texture2D Unit(string unitTypeId, Color team, float scale = 1f)
    {
        using var image = UnitImage(unitTypeId, team, scale);
        return ImageTexture.CreateFromImage(image);
    }

    private static Image UnitImage(string unitTypeId, Color team, float scale = 1f)
    {
        var art = ArtLayout.UnitArtOf(unitTypeId);
        var region = new Rect2I(ArtLayout.FrameIdle * art.CellWidth, art.Row * art.CellHeight, art.CellWidth, art.CellHeight);
        var image = Compose(Sprites.Units(art.Big), Sprites.Units(art.Big, "_team"), region, team, trim: true);

        if (art.Big)
            scale *= ArtLayout.UnitCellHeight / (float)ArtLayout.BigCellSize;

        if (!Mathf.IsEqualApprox(scale, 1f))
            Resize(image, scale);

        return image;
    }

    /// <summary>The building sprite (its sheet's first frame) at its natural size (or scaled), tinted for its owner.</summary>
    public static Texture2D Building(string id, Color team)
    {
        using var image = BuildingImage(id, team);
        return ImageTexture.CreateFromImage(image);
    }

    private static Image BuildingImage(string id, Color team) =>
        Compose(Sprites.Path(id), Sprites.Path(id, "_team"), null, team, frames: ArtLayout.BuildingFrames);

    public static Texture2D BuildingCard(string id, Color team)
    {
        using var source = BuildingImage(id, team);
        using var art = source.GetRegion(source.GetUsedRect());
        float scale = Mathf.Min(30f / art.GetWidth(), 38f / art.GetHeight());
        art.Resize(Mathf.RoundToInt(art.GetWidth() * scale), Mathf.RoundToInt(art.GetHeight() * scale), Image.Interpolation.Lanczos);

        using var image = Image.CreateEmpty(32, 40, false, Image.Format.Rgba8);
        image.Fill(new Color("897046"));

        var sky = new Color("202633");
        var horizon = new Color("9a886a");

        for (int y = 1; y < 39; y++)
            image.FillRect(new Rect2I(1, y, 30, 1), y < 33 ? sky.Lerp(horizon, y / 33f) : new Color("414239"));

        image.BlendRect(art, new Rect2I(Vector2I.Zero, art.GetSize()), new Vector2I((32 - art.GetWidth()) / 2, 39 - art.GetHeight()));

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>A 12×12 gold coin, enlarged <paramref name="scale"/> times.</summary>
    public static Texture2D Coin(int scale = 2)
    {
        var rim = new Color("8a5a14");
        var face = UiPalette.Gold;
        var shine = new Color("fff1a8");
        var shade = new Color("c99418");
        using var image = Image.CreateEmpty(12, 12, false, Image.Format.Rgba8);

        for (int y = 0; y < 12; y++)
        {
            for (int x = 0; x < 12; x++)
            {
                float dx = x - 5.5f, dy = y - 5.5f, d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > 5.6f)
                    continue;

                var c = d > 4.6f ? rim : dx + dy < -3f ? shine : dx + dy > 3f ? shade : face;
                if (x == 6 && y >= 3 && y <= 8)
                    c = shade; // the stamp on the coin

                image.SetPixel(x, y, c);
            }
        }

        return Scaled(image, scale);
    }

    /// <param name="frames">Frames side by side in the sheet: without a region, the first one is taken.</param>
    /// <param name="trim">Cut away the empty margin round the picture (a soldier is much smaller than his cell).</param>
    private static Image Compose(string basePath, string maskPath, Rect2I? region, Color team, int frames = 1,
        bool trim = false)
    {
        using var baseImage = GD.Load<Texture2D>(basePath).GetImage();
        var maskTexture = ResourceLoader.Exists(maskPath) ? GD.Load<Texture2D>(maskPath) : null;
        using var mask = maskTexture?.GetImage();
        if (baseImage.IsCompressed())
            baseImage.Decompress();

        if (mask?.IsCompressed() == true)
            mask.Decompress();

        var r = region ?? new Rect2I(0, 0, baseImage.GetWidth() / frames, baseImage.GetHeight());
        var image = Image.CreateEmpty(r.Size.X, r.Size.Y, false, Image.Format.Rgba8);

        for (int y = 0; y < r.Size.Y; y++)
        {
            for (int x = 0; x < r.Size.X; x++)
            {
                var b = baseImage.GetPixel(r.Position.X + x, r.Position.Y + y);
                var m = mask?.GetPixel(r.Position.X + x, r.Position.Y + y) ?? Colors.Transparent;
                image.SetPixel(x, y, m.A > 0 ? new Color(team.R * m.R, team.G * m.G, team.B * m.B, m.A) : b);
            }
        }

        if (!trim || image.GetUsedRect() is not { Size.X: > 0 } used)
            return image;

        using (image)
            return image.GetRegion(used.Grow(1).Intersection(new Rect2I(Vector2I.Zero, image.GetSize())));
    }

    private static Texture2D Scaled(Image image, float scale)
    {
        if (!Mathf.IsEqualApprox(scale, 1f))
            Resize(image, scale);

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Enlarge on a pixel grid, but sample smoothly when shrinking to preserve fine detail.</summary>
    private static void Resize(Image image, float scale)
    {
        int width = Mathf.Max(1, Mathf.RoundToInt(image.GetWidth() * scale));
        int height = Mathf.Max(1, Mathf.RoundToInt(image.GetHeight() * scale));
        image.Resize(width, height, scale > 1f ? Image.Interpolation.Nearest : Image.Interpolation.Lanczos);
    }
}
