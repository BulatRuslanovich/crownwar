using System;
using Godot;
using Warcrown.World;
using Prop = Warcrown.World.ArtLayout.Prop;

namespace Warcrown.Dev;

public static partial class ArtGenerator
{
    // One row per prop, with the same four-frame clock as the buildings. Bottom-centred at (20, 36).
    private static PixelCanvas Village()
    {
        const int n = ArtLayout.VillageSize;
        var props = Enum.GetValues<Prop>();
        var c = new PixelCanvas(n * ArtLayout.BuildingFrames, n * props.Length) { FlatShading = true };

        foreach (var prop in props)
            for (int frame = 0; frame < ArtLayout.BuildingFrames; frame++)
            {
                var cell = new Rect2I(frame * n, (int)prop * n, n, n);
                c.Origin = cell.Position;
                c.Clip = cell;
                c.GroundShadow(21, 35, prop is Prop.Lamp or Prop.Standard or Prop.Mason ? 6 : 13, 3f, 0.38f);
                VillageProp(c, prop, frame);
                c.Origin = Vector2I.Zero;
                c.RimLight(cell, SkyRim, 0.22f);
                c.SelOut(SilhouetteRim, cell);
            }

        return c;
    }

    private static void VillageProp(PixelCanvas c, Prop prop, int frame)
    {
        switch (prop)
        {
            case Prop.Tent:
                foreach (int side in new[] { -1, 1 })
                {
                    int peg = 20 + side * 17;
                    c.Line(20 + side * 5, 14, peg, 29, RopeR.Light);
                    c.Rect(peg - 1, 27, 2, 5, DarkWoodR.Base);
                    c.Px(peg - 1, 27, WoodR.Glint);
                }

                c.Stroke(19, 9, 19, 34, 2, WoodR);
                c.Polygon(new Vector2[] { new(4, 33), new(15, 13), new(25, 13), new(36, 33), new(24, 35), new(10, 34) },
                    ParchmentR, (x, y) => 1.4f - x * 0.07f - y * 0.018f + 0.3f * Mathf.Cos(x));
                c.TeamStroke(15, 14, 25, 14, 3);
                c.TeamStroke(15, 15, 6, 32, 2);
                c.Line(16, 16, 8, 32, ParchmentR.Glint);
                c.Line(25, 16, 34, 32, RopeR.Shade);
                c.TeamStroke(7, 32, 16, 33, 2);
                c.Ball(19, 9, 1.5f, 1.5f, BrassR, 1);
                c.Taper(23, 18, 24, 35, 1, 13, DarkWoodR, -1.5f);
                c.Stroke(23, 17, 16, 34, 2, ParchmentR, 1f);
                c.Stroke(23, 17, 31, 34, 2, PlasterR);
                c.LitSoft(20, 26, 9, 9, FireGlow);
                break;

            case Prop.Fire:
                for (int i = 0; i < 10; i++)
                    c.Ball(20 + 10 * Mathf.Cos(i * Mathf.Tau / 10), 32 + 3 * Mathf.Sin(i * Mathf.Tau / 10), 2, 1.5f, StoneR);

                c.Stroke(13, 30, 25, 34, 3, DarkWoodR);
                c.Stroke(14, 34, 26, 30, 3, WoodR);
                Flames(c, 20, 32, frame);
                c.Px(18 + frame, 17 - frame, FireLight);
                break;

            case Prop.Cart:
                c.Stroke(10, 28, 35, 31, 2, WoodR);
                Barrel(c, 12, 24);
                c.Block(16, 16, 10, 7, WoodR, top: 2);
                c.Line(17, 21, 24, 16, WoodR.Glint);
                c.Block(9, 20, 19, 9, DarkWoodR);
                c.Column(9, 21, 19, 3, WoodR, horizontal: true);
                c.TeamColumn(15, 19, 8, 8);
                c.Line(15, 25, 22, 25, BrassR.Light);

                foreach (int x in new[] { 12, 24 })
                {
                    c.Ball(x, 31, 5, 5, IronR);
                    c.Ball(x, 31, 4, 4, WoodR);
                    c.Disc(x, 31, 3, DarkWoodR.Deep);
                    c.Line(x - 3, 31, x + 3, 31, WoodR.Light);
                    c.Line(x, 28, x, 34, WoodR.Light);
                    c.Ball(x, 31, 1, 1, GoldR);
                }
                break;

            case Prop.Cottage:
                c.Block(8, 17, 24, 19, PlasterR);

                foreach (int x in new[] { 8, 19, 30 })
                    c.Column(x, 17, 2, 19, DarkWoodR);

                c.Block(8, 32, 24, 4, WallR);
                ShutteredWindow(c, 12, 23, 5, 5);
                c.Block(10, 29, 9, 3, WoodR);
                c.Rect(10, 28, 9, 2, MossR.Light);
                c.Px(11, 28, WaxR.Light);
                c.Px(14, 29, GoldR.Glint);
                c.Px(17, 28, WaxR.Glint);
                ArchDoor(c, 22, 23, 7, 13);
                c.Block(24, 5, 5, 9, WallR);
                c.Block(23, 4, 7, 3, FlagstoneR);
                SlateRoof(c, 6, 34, 10, 14, 0.4f, 43);
                SlateRoof(c, 6, 34, 14, 20, -0.5f, 31);
                c.Block(6, 19, 28, 2, WoodR);
                c.Polygon(new Vector2[] { new(6, 19), new(14, 7), new(22, 19) }, PlasterR,
                    (x, y) => x < 14 ? 0.6f : -0.4f);
                c.Column(13, 9, 2, 10, DarkWoodR);
                c.Stroke(7, 15, 14, 19, 1.5f, WoodR);
                c.Stroke(14, 19, 21, 15, 1.5f, WoodR);

                foreach (int side in new[] { -1, 1 })
                {
                    c.Stroke(14, 7, 14 + side * 9, 20, 3, DarkWoodR);
                    c.TeamStroke(14, 5, 14 + side * 10, 19, 2.5f, -side * 0.7f);
                }

                c.Px(14, 5, GoldR.Glint);
                break;

            case Prop.Market:
                c.Column(8, 15, 2, 20, WoodR);
                c.Column(30, 15, 2, 20, WoodR);
                c.Block(7, 27, 24, 8, WoodR);
                c.Rect(7, 30, 24, 1, DarkWoodR.Shade);
                c.Rect(7, 33, 24, 1, DarkWoodR.Shade);

                for (int i = 0; i < 10; i++)
                    c.Ball(9 + i * 2, 26 + i % 2, 2, 2, i < 5 ? WaxR : GoldR, 0.5f);

                for (int i = 0; i < 7; i++)
                {
                    int x = 5 + i * 4;
                    var stripe = i % 2 == 0 ? (Ramp?)null : ParchmentR;
                    int ridge = 9 + i * 3;
                    c.Polygon(new Vector2[] { new(ridge, 10), new(ridge + 3, 10), new(x + 4, 20), new(x, 20) },
                        stripe, (px, py) => 0.9f - (py - 10) * 0.12f);

                    if (stripe is { } cloth)
                        c.Ball(x + 2, 20, 2, 2.5f, cloth);
                    else
                        c.TeamBall(x + 2, 20, 2, 2.5f);
                }

                c.Block(8, 9, 23, 2, DarkWoodR);
                Barrel(c, 32, 35);
                break;

            case Prop.Well:
                c.Ball(20, 32, 10, 4, WallR);
                c.Column(10, 27, 20, 6, WallR);
                c.Ball(20, 27, 10, 4, WallLightR);
                c.Ball(20, 27, 7, 2.5f, GlassR);
                c.Line(15, 28, 24, 28, new Color("40728a"));
                c.Line(15, 28, 17, 28, new Color("9bd1cb"));
                c.Rect(15, 31, 1, 3, WallR.Shade);
                c.Rect(24, 31, 1, 3, WallR.Shade);
                c.Column(12, 15, 2, 14, WoodR);
                c.Column(26, 15, 2, 14, WoodR);
                c.Column(11, 19, 19, 2, DarkWoodR, horizontal: true);
                c.Line(29, 20, 29, 23, BrassR.Light);
                c.Line(20, 19, 20, 24, RopeR.Light);
                c.Block(18, 23, 5, 4, WoodR);
                c.Line(18, 24, 22, 24, IronR.Glint);
                SlateRoof(c, 9, 31, 12, 18, 0.1f, 35);
                c.Line(9, 18, 30, 18, WoodR.Light);
                break;

            case Prop.Lamp:
                c.Column(17, 12, 3, 24, DarkWoodR);
                c.Block(15, 32, 7, 4, FlagstoneR);
                c.Line(19, 17, 24, 12, WoodR.Light);
                c.Block(16, 11, 13, 2, WoodR);
                c.Line(26, 13, 26, 16, BrassR.Base);
                c.Taper(26, 15, 26, 18, 2, 9, IronR);
                c.Block(23, 18, 7, 7, IronR);
                c.Rect(24, 19, 5, 5, FireGlow);
                c.Rect(25, 19, 3, 4, FireLight);
                c.Px(26, 25, BrassR.Light);
                c.Lit(24, 19, 5, 5, WindowGlow);
                c.LitSoft(21, 16, 11, 11, FireGlow.Darkened(0.55f));
                break;

            case Prop.Statue:
                c.Block(9, 30, 22, 6, WallR, top: 2);
                c.Block(12, 25, 16, 6, WallLightR, top: 2);
                c.Block(15, 16, 10, 10, WallLightR);
                c.Ball(20, 13, 4, 5, GoldR);
                c.Taper(20, 15, 20, 23, 12, 7, GoldR);
                c.Stroke(15, 17, 11, 11, 2, GoldR);
                c.Stroke(11, 6, 11, 25, 1.5f, GoldR, 1f);
                c.Taper(11, 3, 11, 9, 1, 4, BrassR, 1);
                c.Rect(17, 13, 7, 1, BrassR.Deep);
                c.Rect(20, 12, 1, 4, GoldR.Glint);
                c.TeamStroke(19, 8, 15, 6, 3);
                c.Ball(25, 20, 4, 5, BrassR);
                Lily(c, 25, 20);
                c.TeamRect(17, 26, 6, 4);
                break;

            case Prop.Standard:
                Flag(c, 15, 5, frame, 14, 29);
                c.Block(12, 30, 7, 5, FlagstoneR);
                break;

            case Prop.Stores:
                Barrel(c, 29, 32);

                for (int i = 0; i < 3; i++)
                {
                    int x = i == 2 ? 11 : 6 + 11 * i, y = i == 2 ? 16 : 26;
                    c.Block(x, y, 11, 10, DarkWoodR, top: 2);
                    c.Block(x, y + 1, 11, 2, WoodR);
                    c.Stroke(x, y + 8, x + 10, y + 1, 1.5f, WoodR, 0.7f);
                }
                break;

            case Prop.Drill:
                WeaponRack(c, 7, 34);
                c.Column(26, 16, 3, 20, DarkWoodR);
                c.Stroke(20, 21, 34, 21, 2.5f, WoodR);
                c.Ball(27, 14, 3.6f, 4, GambesonR);
                c.Ball(27, 22, 5, 5, ParchmentR);
                c.Ball(27, 22, 3, 3, WaxR);
                c.Px(27, 22, FireLight);
                break;

            case Prop.Mason:
                int lift = frame % 2, step = frame == 1 ? 2 : frame == 3 ? -2 : 0;
                c.Stroke(19, 30, 19 - step, 35, 2, BootR);
                c.Stroke(21, 30, 21 + step, 35, 2, BootR);
                c.TeamColumn(17, 25 + lift, 6, 6);
                c.Ball(20, 22 + lift, 3, 3, SkinR);
                c.Ball(20, 20 + lift, 4, 2, GambesonR);
                c.Stroke(17, 27 + lift, 24, 28 + lift, 2f, SkinR);
                c.Block(22, 24 + lift, 5, 5, WoodR);
                break;

            case Prop.Rubble:
                c.Stroke(8, 35, 27, 25, 3, DarkWoodR);

                for (int i = 0; i < 12; i++)
                    c.Ball(5 + (i * 13 % 29), 35 - i * 5 % 7, 3, 2, i % 2 == 1 ? WallR : IronR);

                Flames(c, 23, 30, frame, 0.6f);
                break;
        }
    }
}
