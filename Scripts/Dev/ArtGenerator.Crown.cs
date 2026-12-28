using Godot;
using System.IO;

namespace Warcrown.Dev;

public static partial class ArtGenerator
{
    // Allow an incremental art export without rewriting all the unrelated terrain and UI sheets.
    public static void ExportKingdoms(string directory)
    {
        Directory.CreateDirectory(directory);
        var (soldiers, beasts) = Units();
        soldiers.Save(Path.Combine(directory, "units.png"), Path.Combine(directory, "units_team.png"));
        beasts.Save(Path.Combine(directory, "units_big.png"), Path.Combine(directory, "units_big_team.png"));
        SaveKingdomBuildings(directory);
    }

    private static void SaveKingdomBuildings(string directory, string? previewDir = null)
    {
        void Save(string name, PixelCanvas art)
        {
            art.Save(Path.Combine(directory, name + ".png"), Path.Combine(directory, name + "_team.png"),
                Path.Combine(directory, name + "_lights.png"));
            if (previewDir != null)
                SavePreview(art, Path.Combine(previewDir, name + ".png"));
        }
        Save("outpost", Outpost());
        Save("castle", Castle());
        Save("palace", Palace());
        Save("citadel", Citadel());
        Save("fort", Fort());
        Save("barracks", Barracks());
        Save("watchtower", Watchtower());
        for (int tier = 1; tier <= 3; tier++)
        {
            string suffix = tier == 1 ? "" : $"_t{tier}";
            Save("mine" + suffix, Mine(tier));
            Save("tower" + suffix, Tower(tier));
            Save("catapult" + suffix, Catapult(tier));
        }
        Save("village", Village());
        var gold = Deposit();
        gold.Save(Path.Combine(directory, "gold.png"));
        if (previewDir != null)
            SavePreview(gold, Path.Combine(previewDir, "gold.png"));
    }

    private static void CrownSoldier(Figure f, Pose p, string kind)
    {
        bool guard = kind == "guard", engineer = kind == "engineer", standard = kind == "standard";
        var b = new Body(f, p, guard ? Knight : engineer ? Stocky : Trooper);
        var metal = guard ? BrassR : PlateR;
        var cloth = engineer ? LeatherR : DoubletR;
        b.Shadow();
        if (b.Lying)
        {
            if (engineer)
                Hammer(f, new Vector2(14, 38), new Vector2(5, 37));
            else
                Spear(f, 2, 38, 26, 37);
            if (standard)
                f.TeamStroke(24, 36, 16, 36, 3);
            b.Arm(false, b.HangingHand(false), cloth);
            b.Leg(false, TrousersR, BootR);
            b.Torso(cloth);
            b.Leg(true, TrousersR, BootR);
            b.Belt();
            b.Face();
            b.KettleHat(metal, b.DroppedHelm(1f));
            b.Arm(true, b.HangingHand(true), cloth);
            return;
        }

        if (guard || standard)
            b.Cloak(16f);
        b.Leg(false, TrousersR, BootR);
        b.Leg(true, TrousersR, BootR);
        b.Torso(cloth);
        if (!engineer)
            b.Cuirass(guard ? BlackSteelR : MailR);
        b.Belt();
        b.Tabard(guard ? 10f : 6f, strips: guard);
        b.Face();
        if (guard)
        {
            b.GreatHelm(BlackSteelR);
            b.Plume(b.Head.X - 1, b.Head.Y - 4, 9);
            f.Stroke(b.Head.X - 3, b.Head.Y - 2, b.Head.X + 4, b.Head.Y - 2, 1.6f, BrassR, 1f);
        }
        else if (engineer)
        {
            b.Hood(LeatherR);
            b.Scarf();
            var pack = b.Hip - new Vector2(5, 6);
            f.Stroke(pack.X, pack.Y - 4, pack.X, pack.Y + 3, 5, DarkWoodR);
            f.Stroke(pack.X - 2, pack.Y - 4, pack.X + 1, pack.Y - 4, 3, ParchmentR);
            f.TeamStroke(pack.X - 2, pack.Y, pack.X + 1, pack.Y, 2);
        }
        else
            b.KettleHat(standard ? BrassR : BlackSteelR);

        var far = b.Arm(false, b.FarShoulder + new Vector2(2.5f, p.Windup ? 3f : 5f), cloth, metal);
        if (guard || kind == "spearman")
            KiteShield(f, far + new Vector2(1f, 1f), guard ? 1f : 0.72f);

        var hand = b.NearShoulder + new Vector2(1, 5);
        if (engineer)
        {
            hand += p.Windup ? new Vector2(-4, -10) : p.Strike ? new Vector2(5, -2) : Vector2.Zero;
            Hammer(f, hand, hand + (p.Windup ? new Vector2(-7, -5) :
                p.Strike ? new Vector2(8, p.Follow ? 5 : 1) : new Vector2(7, 5)));
        }
        else if (standard)
        {
            float x = hand.X - 1, y = hand.Y - 23 + (p.Windup ? -2 : p.Strike ? 2 : 0);
            f.Stroke(x, 38, x, y, 2f, DarkWoodR, 0.5f);
            f.Ball(x, y - 1, 1.8f, 2, GoldR, 0.8f);
            for (int i = 1; i <= 13; i++)
            {
                float wave = Mathf.Sin(i * 0.5f - p.Phase * Mathf.Tau);
                float top = y + 1 + wave * i * 0.12f;
                f.TeamStroke(x - i, top, x - i, top + 8, 1.4f, wave);
                f.Dot(x - i, top + 8, GoldR.Light);
            }
            f.Stroke(x - 6, y + 2, x - 6, y + 7, 1.7f, GoldR, 1f);
            f.Stroke(x - 8, y + 4, x - 4, y + 4, 1.7f, GoldR, 1f);
        }
        else
        {
            hand.X += p.Windup ? -4 : p.Strike ? 5 : -1;
            var direction = p.Strike ? new Vector2(1, p.Follow ? 0f : -0.15f) :
                p.Windup ? new Vector2(0.8f, -0.6f) : new Vector2(0.12f + b.Swing * 0.025f, -1);
            var butt = hand - direction * (p.Strike ? 17 : 11);
            var tip = hand + direction * (p.Strike ? 9 : 19);
            if (guard)
                Halberd(f, butt.X, butt.Y, tip.X, tip.Y);
            else
                Spear(f, butt.X, butt.Y, tip.X, tip.Y);
            if (!p.Strike && !p.Windup)
                Pennon(f, p, tip.X, tip.Y + 2, 6);
        }
        b.Arm(true, hand, cloth, engineer ? LeatherR : metal);
        if (!engineer)
            b.Pauldron(true, metal);
    }

    private static void Hammer(Figure f, Vector2 hand, Vector2 end)
    {
        var axis = (end - hand).Normalized();
        var side = axis.Orthogonal() * 2.8f;
        f.Stroke(hand.X - axis.X * 2, hand.Y - axis.Y * 2, end.X, end.Y, 1.8f, WoodR);
        f.Stroke(end.X - side.X, end.Y - side.Y, end.X + side.X, end.Y + side.Y, 3.8f, PlateR, 0.4f);
        f.Ball(end.X, end.Y, 1f, 1f, BrassR);
    }

    private static void Caravan(Figure f, Pose p)
    {
        f.Shadow(16, 14);
        if (p.Lying)
        {
            f.Stroke(3, 37, 26, 34, 3, DarkWoodR);
            f.TeamStroke(6, 34, 12, 30, 3f);
            Wheel(f, 7, 35, 3, 1);
            for (int i = 0; i < 10; i++)
                f.Ball(13 + i * 7 % 17, 33 + i * 3 % 5, 1.5f, 1f, GoldR, 0.8f);
            return;
        }
        f.Shift = new Vector2(0, p.Sink * 0.55f + (p.Hurt ? 1 : 0));
        int turn = p.Act == Act.Walk ? p.Index : 0;
        f.Stroke(2, 31, 31, 31, 3, DarkWoodR);
        if (p.Act == Act.Walk && p.Passing)
            f.Shift += Vector2.Up;
        f.Poly(WoodR, (x, y) => 0.5f - (y - 24) / 5, 3, 22, 27, 22, 25, 32, 5, 32);
        for (int i = 0; i < 3; i++)
            f.Stroke(5, 24 + i * 3, 25, 24 + i * 3, 1f, DarkWoodR);
        for (int i = 0; i < 3; i++)
            f.Ball(10 + i * 5, 20, 5, 6f, ParchmentR, 0.35f - 0.3f * i);
        f.Poly(null, (x, y) => 0.9f - (y - 15) * 0.28f,
            11, 14, 17, 14, 19, 23, 15, 27, 10, 23);
        f.Stroke(13, 23, 17, 23, 2, GoldR, 0.8f);
        foreach (int i in new[] { 6, 23 })
            f.Stroke(i, 22, i, 31, 1.5f, IronR);
        f.Stroke(7, 17, 7, 6, 1.4f, DarkWoodR);
        Pennon(f, p, 7, 6, 6);
        f.Ball(26, 25, 2f, 2.6f, GoldR, 1.1f);
        f.Dot(26, 24, Holy);
        Wheel(f, 8, 34.5f, 4, turn);
        Wheel(f, 22, 34.5f, 4, turn);
    }
}
