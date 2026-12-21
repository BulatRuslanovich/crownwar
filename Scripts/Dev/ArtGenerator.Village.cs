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
                c.Stroke(19, 9, 19, 34, 2, WoodR);
                c.Polygon(new Vector2[] { new(4, 33), new(15, 13), new(25, 13), new(36, 33), new(24, 35), new(10, 34) },
                    ParchmentR, (x, y) => 1.4f - x * 0.07f - y * 0.018f + 0.3f * Mathf.Cos(x));
                c.TeamStroke(15, 14, 25, 14, 3);
                c.TeamStroke(15, 15, 6, 32, 2);
                c.Taper(23, 18, 24, 35, 1, 13, DarkWoodR, -1.5f);
                c.Stroke(23, 17, 16, 34, 2, ParchmentR, 1f);
                c.Stroke(23, 17, 31, 34, 2, PlasterR);
                c.LitSoft(18, 28, 12, 8, FireGlow);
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
                Barrel(c, 12, 31);
                c.Stroke(10, 28, 35, 31, 2, WoodR);
                c.Block(9, 20, 19, 9, DarkWoodR);
                c.Column(9, 21, 19, 3, WoodR, horizontal: true);
                c.TeamColumn(15, 19, 8, 8);
                foreach (int x in new[] { 12, 24 })
                {
                    c.Ball(x, 31, 4, 4, IronR);
                    c.Ball(x, 31, 3, 3, WoodR);
                    c.Ball(x, 31, 1, 1, GoldR);
                }
                break;
            case Prop.Cottage:
                c.Block(8, 17, 24, 19, PlasterR);
                foreach (int x in new[] { 8, 19, 30 })
                    c.Column(x, 17, 2, 19, DarkWoodR);
                c.Block(8, 32, 24, 4, WallR);
                ShutteredWindow(c, 12, 23, 4, 5);
                ArchDoor(c, 22, 23, 7, 13);
                c.Block(24, 5, 5, 9, WallR);
                c.Block(23, 4, 7, 3, FlagstoneR);
                SlateRoof(c, 6, 34, 10, 14, 0.4f, 43);
                SlateRoof(c, 6, 34, 14, 20, -0.5f, 31);
                c.Block(6, 19, 28, 2, WoodR);
                break;
            case Prop.Market:
                c.Column(8, 15, 2, 20, WoodR);
                c.Column(30, 15, 2, 20, WoodR);
                c.Block(7, 27, 24, 8, WoodR);
                for (int i = 0; i < 10; i++)
                    c.Ball(9 + i * 2, 26 + i % 2, 2, 2, i < 5 ? WaxR : GoldR, 0.5f);
                for (int i = 0; i < 7; i++)
                {
                    int x = 5 + i * 4;
                    if (i % 2 == 0)
                    {
                        c.TeamColumn(x, 12, 4, 9);
                        c.TeamBall(x + 2, 21, 2, 2);
                    }
                    else
                    {
                        c.Column(x, 12, 4, 9, ParchmentR);
                        c.Ball(x + 2, 21, 2, 2, ParchmentR);
                    }
                }
                c.Block(6, 11, 28, 2, DarkWoodR);
                Barrel(c, 32, 35);
                break;
            case Prop.Well:
                c.Ball(20, 32, 10, 4, WallR);
                c.Column(10, 27, 20, 6, WallR);
                c.Ball(20, 27, 10, 4, WallLightR);
                c.Ball(20, 27, 7, 2.5f, GlassR);
                c.Column(12, 15, 2, 14, WoodR);
                c.Column(26, 15, 2, 14, WoodR);
                c.Stroke(20, 16, 20, 25, 1, RopeR);
                c.Block(17, 22, 6, 5, DarkWoodR);
                SlateRoof(c, 9, 31, 12, 18, 0.1f, 35);
                break;
            case Prop.Lamp:
                c.Column(17, 12, 3, 24, DarkWoodR);
                c.Block(16, 12, 12, 2, WoodR);
                c.Block(22, 15, 6, 9, IronR);
                c.Rect(23, 17, 4, 5, FireLight);
                c.LitSoft(20, 14, 10, 11, WindowGlow);
                break;
            case Prop.Statue:
                c.Block(9, 30, 22, 6, WallR, top: 2);
                c.Block(12, 25, 16, 6, WallLightR, top: 2);
                c.Block(15, 16, 10, 10, WallLightR);
                c.Ball(20, 13, 4, 5, GoldR);
                c.Taper(20, 15, 20, 23, 12, 7, GoldR);
                c.Stroke(15, 17, 11, 11, 2, GoldR);
                c.Stroke(11, 6, 11, 25, 1.5f, GoldR, 1f);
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
