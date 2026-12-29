using Godot;

namespace Warcrown.Dev;

public static partial class ArtGenerator
{
    /// <summary>A projecting timber gable with an overhanging slate roof and a recessed triangular face.</summary>
    private static void Gable(PixelCanvas c, int x, int peak, int foot, int half)
    {
        int eave = foot - 5;
        c.Block(x - half + 3, eave - 2, half * 2 - 5, 8, DarkWoodR);
        c.Polygon(new Vector2[] { new(x - half, eave), new(x, peak), new(x + half, eave) },
            PlasterR, (px, py) => (px < x ? 0.6f : -0.1f) - ((py - peak) % 4 == 0 ? 0.4f : 0));
        c.Column(x - 1, peak + 2, 3, eave - peak, DarkWoodR);

        foreach (int side in new[] { -1, 1 })
        {
            int end = x + side * half;
            c.Stroke(x, eave - 3, x + side * (half - 4), eave - 9, 2.4f, WoodR);
            c.Stroke(x, peak + 3, end, eave + 3, 4, DarkWoodR, -0.6f);
            c.TeamStroke(x, peak, end + side, eave + 1, 4f, side < 0 ? 0.4f : -0.8f);
            c.Line(x, peak - 2, end + side, eave - 1, side < 0 ? SteelR.Light : SlateR.Light);
            c.Ball(end, eave + 2, 1.6f, 2, BrassR, 0.6f);
        }

        c.Block(x - half + 2, eave, half * 2 - 3, 3, WoodR, top: 1);
        c.Ball(x, peak - 1, 2, 2, GoldR, 0.6f);
    }

    /// <summary>Eight panes between lead spokes. Only the coloured glass glows after sunset.</summary>
    private static void RoseWindow(PixelCanvas c, int x, int y, int radius)
    {
        c.Ball(x, y, radius + 2, radius + 2, WallR, -0.5f);
        c.Ball(x, y, radius + 1, radius + 1, BrassR, 0.4f);
        c.Disc(x, y, radius, GlassR.Deep);

        for (int j = -radius; j <= radius; j++)
            for (int i = -radius; i <= radius; i++)
            {
                float r = Mathf.Sqrt(i * i + j * j);
                if (r >= radius - 1 || r < 3 || i == 0 || j == 0 || Mathf.Abs(i) == Mathf.Abs(j))
                    continue;

                bool amber = r < radius * 0.56f;
                var glass = amber ? new Color("ec983b") :
                    Mathf.Abs(i) > Mathf.Abs(j) ? new Color("b64049") : new Color("3581ac");
                if (r > radius - 2)
                    glass = glass.Lightened(0.35f);

                c.Px(x + i, y + j, glass.Darkened(0.16f));
                c.Lit(x + i, y + j, 1, 1, glass);
            }

        c.Ball(x, y, 2, 2, GoldR, 1);
        c.LitSoft(x - 2, y - 2, 5, 5, WindowGlow);
    }

    // All three capitals share the same 3x3 footprint, gate centre and articulation point.
    private static PixelCanvas Outpost() => Sheet(96, 122, (c, frame) =>
    {
        Palisade(c, 5, 91, 47, 86, -0.5f);
        Flagstones(c, 8, 78, 80, 31, CourtR, 24);
        Flag(c, 48, 3, frame, 18, 24);

        // A timber-framed keep on a low stone foundation, with a steep tiled roof.
        Ashlar(c, 24, 78, 48, 20, WallR, 2);
        c.Block(24, 44, 48, 35, PlasterR);

        for (int x = 25; x < 72; x += 15)
        {
            c.Column(x, 44, 3, 37, DarkWoodR);
            if (x < 70)
                c.Stroke(x, 68, x + 14, 78, 2.2f, DarkWoodR);
        }

        c.Block(23, 65, 50, 3, WoodR);

        for (int x = 31; x < 70; x += 15)
            ShutteredWindow(c, x, 53, 5, 8);

        SlateRoof(c, 20, 76, 23, 30, 0.6f, 4);
        SlateRoof(c, 20, 76, 30, 47, -0.3f, 7);
        c.Block(19, 46, 58, 3, DarkWoodR);
        c.Column(21, 28, 54, 2, WoodR, horizontal: true);
        Gable(c, 48, 16, 47, 15);
        c.Ball(48, 34, 6, 6, DarkWoodR);
        c.TeamBall(48, 34, 5, 5);
        Lily(c, 48, 34);
        Banner(c, 41, 47, 14, 27);
        ArchDoor(c, 41, 79, 14, 19);
        Barrel(c, 34, 96);
        WeaponRack(c, 60, 98);

        foreach (int x in new[] { 4, 70 })
        {
            Palisade(c, x + 2, x + 20, 62, 117, 0.2f);
            c.Block(x, 63, 22, 16, WoodR);

            for (int i = 3; i < 21; i += 6)
                Slit(c, x + i, 65, 8);

            c.Block(x - 1, 76, 24, 4, DarkWoodR);
            ConeRoof(c, x + 11, 58, 13, 19, salt: x);
            c.Ball(x + 11, 39, 1.5f, 2f, BrassR, 1);
            c.Column(x + 1, 64, 20, 2, WoodR, horizontal: true);
            Banner(c, x + 6, 79, 10, 15);
        }

        Palisade(c, 3, 37, 94, 120, 0.3f);
        Palisade(c, 59, 93, 94, 120, -0.1f);

        foreach (int x in new[] { 3, 59 })
        {
            c.Block(x, 101, 34, 3, DarkWoodR);
            c.Block(x, 115, 34, 3, DarkWoodR);

            for (int i = 3; i < 34; i += 7)
            {
                c.Px(x + i, 102, IronR.Light);
                c.Px(x + i, 116, IronR.Light);
            }
        }

        c.Block(33, 89, 30, 31, WoodR);
        Gate(c, 38, 95, 20, 25);
        SlateRoof(c, 30, 66, 83, 91, 0.3f, 12);
        c.Block(30, 90, 36, 3, DarkWoodR, top: 1);
        c.Ball(48, 89, 6, 6, BrassR, 1);
        c.TeamBall(48, 89, 5, 5);
        Lily(c, 48, 89);
        Torch(c, 29, 99, frame);
        Torch(c, 66, 99, (frame + 2) % 4);
    });

    private static PixelCanvas Palace() => Sheet(104, 176, (c, frame) =>
    {
        foreach (int x in new[] { 17, 87 })
        {
            var top = RoundTower(c, x, 116, 12, 57, WallR, salt: x);
            Flag(c, x, 12, (frame + x) % 4, 12, 22);
            ConeRoof(c, x, top.Y, 14, 32, gilded: true, salt: x);
            ArchWindow(c, x - 2, 67, 4, 12);
            IronBand(c, x, 85, 12);
        }

        Ashlar(c, 16, 94, 72, 44, WallR, 3);
        Battlement(c, 16, 94, 72, WallLightR, GoldR);
        Flag(c, 51, 3, frame, 25, 30);
        Flagstones(c, 30, 26, 44, 13, FlagstoneR, 5);
        Battlement(c, 30, 26, 44, WallLightR, GoldR);
        Ashlar(c, 30, 39, 44, 95, WallLightR, 8, grime: false);
        Battlement(c, 30, 39, 44, WallLightR, GoldR);
        c.Block(30, 40, 44, 3, GoldR);

        for (int x = 35; x <= 65; x += 10)
        {
            ArchWindow(c, x, 50, 5, 15);
            c.Lit(x + 1, 55, 3, 4, x < 48 ? new Color("70d3f0") : new Color("ff9968"));
            c.Rect(x, 58, 5, 1, IronR.Shade);
            ArchWindow(c, x, 104, 5, 9);
        }

        foreach (int x in new[] { 27, 71 })
        {
            c.Block(x, 43, 6, 89, FlagstoneR);

            for (int y = 44; y < 112; y += 24)
                c.Block(x - 1, y, 8, 3, GoldR);

            ConeRoof(c, x + 3, 42, 6, 22, gilded: true, salt: x);
        }

        RoseWindow(c, 52, 84, 12);

        foreach (int x in new[] { 34, 66 })
            Banner(c, x, 68, 5, 24);

        Flagstones(c, 17, 125, 70, 9, CourtR, 3);
        Ashlar(c, 17, 134, 70, 40, WallR, 3);
        Battlement(c, 17, 134, 70, WallLightR, GoldR);
        Ashlar(c, 34, 127, 36, 47, WallLightR, 15);
        Battlement(c, 34, 127, 36, WallLightR, GoldR);
        Gate(c, 40, 142, 24, 32, gilded: true);
        c.Block(44, 127, 17, 12, GoldR, top: 2);
        c.TeamColumn(45, 128, 15, 10, 0.2f);
        CrownMark(c, 52, 133);
        Torch(c, 35, 148, frame);
        Torch(c, 69, 148, (frame + 2) % 4);

        foreach (int x in new[] { 16, 88 })
        {
            var top = RoundTower(c, x, 174, 13, 61, WallLightR, salt: x + 1);
            RingBattlement(c, x, top.Y, 15, WallLightR, GoldR,
                () => ConeRoof(c, x, top.Y, 12, 30, gilded: true, salt: x));
            ArchWindow(c, x - 2, 117, 4, 9);
            IronBand(c, x, 132, 13);
            IronBand(c, x, 167, 13);
            Banner(c, x - 7, 134, 14, 26);
            c.Ball(x, 81, 2f, 3f, GoldR, 1f);
        }
    });
}
