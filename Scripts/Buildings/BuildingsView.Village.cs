using System.Collections.Generic;
using Godot;
using Warcrown.Core;
using Warcrown.Sim.Buildings;
using Warcrown.Sim.World;
using Warcrown.World;
using Prop = Warcrown.World.ArtLayout.Prop;

namespace Warcrown.Buildings;

/// <summary>Cosmetic, drawn below all actors. A prop never reserves a simulation cell or intercepts input.</summary>
public partial class BuildingsView
{
    private readonly Node2D _village = new() { Name = "Village" };
    private readonly Node2D _villageLight = new() { Name = "VillageLight" };
    private readonly HashSet<Cell> _plots = new();
    private Texture2D _props = null!, _banners = null!, _windows = null!;
    private float _villageTime;
    private int _villageFrame = -1;
    private readonly List<(Rect2 Rect, Rect2 Source, float Glow)> _litPlots = new();

    private void InitializeVillage()
    {
        _props = GD.Load<Texture2D>(Sprites.Path("village"));
        _banners = GD.Load<Texture2D>(Sprites.Path("village", "_team"));
        _windows = GD.Load<Texture2D>(Sprites.Path("village", "_lights"));
        _village.Draw += DrawVillage;
        _villageLight.Draw += DrawVillageLights;
        _villageLight.Material = _additive;
        _match.GetNode<Node2D>("GroundEffects").AddChild(_village);
        _village.AddChild(_villageLight);
    }

    private void UpdateVillage(float dt)
    {
        _villageTime += dt;
        int frame = (int)(_villageTime * 10);
        if (frame == _villageFrame)
            return;

        _villageFrame = frame;
        _village.QueueRedraw();
        _villageLight.Visible = _match.NightAmount > 0.01f;

        if (_villageLight.Visible)
        {
            _villageLight.Modulate = _match.Lit(Colors.White) * _match.NightAmount;
            _villageLight.QueueRedraw();
        }

        // A scout can see the silhouette of the capital, never an update to a building hidden by fog.
        foreach (var view in _views.Values)
        {
            var b = view.Building;
            if (!b.Type.IsCapital || !view.Visible || view.Ghost)
                continue;

            int barracks = 0, investment = 0;

            foreach (var other in _match.Sim.Buildings)
            {
                if (b.FactionId != other.FactionId || !other.IsComplete)
                    continue;

                if (other.Type.UnlocksUnits)
                    barracks++;
                investment += other.Invested;
            }

            int stage = barracks >= 3 && investment >= 950 ? 3 : barracks >= 1 && investment >= 250 ? 2 : 1;
            view.ShowCapital(stage);
        }
    }

    private void DrawVillage()
    {
        _litPlots.Clear();
        _plots.Clear();

        if (_match.Camera.ZoomLevel < 0.5f)
            return;

        var bounds = _match.Camera.VisibleRect.Grow(220);

        foreach (var view in _views.Values)
        {
            var b = view.Building;
            if (!view.Visible || view.Ghost || !b.IsComplete || !bounds.HasPoint(view.Position))
                continue;

            if (b.Type.IsCapital)
                DrawTown(b, view.CapitalStage);
            else if (b.Type.IsMine && b.Deposit is { IsExhausted: false })
            {
                Plot(b, Prop.Stores, -1, 1);
                Plot(b, Prop.Mason, 1, 2);
            }
            else if (b.Type.UnlocksUnits)
                Plot(b, Prop.Drill, 2, 1);
        }
    }

    private void DrawTown(Building b, int stage)
    {
        bool sacked = b.Health * 2 < b.MaxHealth;
        Plot(b, sacked ? Prop.Rubble : Prop.Tent, -1, 1);
        Plot(b, Prop.Fire, -1, 3);
        Plot(b, sacked ? Prop.Rubble : Prop.Cart, 3, 3);
        Plot(b, stage >= 2 ? Prop.Cottage : Prop.Tent, 4, 1);

        if (stage >= 2)
        {
            Plot(b, sacked ? Prop.Rubble : Prop.Cottage, -2, 2);
            Plot(b, Prop.Well, 3, 4);
            Plot(b, Prop.Market, -2, 4);
            Plot(b, Prop.Lamp, 2, 4);

            if (!sacked)
                Plot(b, Prop.Mason, -1, 4);
        }

        if (stage == 3)
        {
            Plot(b, Prop.Statue, 0, 5);
            Plot(b, Prop.Lamp, -2, 3);
            Plot(b, Prop.Cottage, -3, 1);
            Plot(b, sacked ? Prop.Rubble : Prop.Cottage, 4, 3);
            Plot(b, Prop.Market, 5, 2);
        }

        // Army size is private. Only one's own capital displays the mustering flags.
        if (b.FactionId == _match.LocalFactionId && _match.Sim.GetFaction(b.FactionId) is { Population: >= 20 })
        {
            Plot(b, Prop.Standard, 0, 3);
            Plot(b, Prop.Standard, 2, 3);
        }
    }

    private void Plot(Building b, Prop prop, int dx, int dy)
    {
        var cell = new Cell(b.Anchor.X + dx, b.Anchor.Y + dy);
        var map = _match.Sim.Map;

        if (!map.InBounds(cell) || !_match.Fog.IsVisible(cell) || map.GetTerrain(cell) != Terrain.Grass
            || map.IsOccupied(cell) || _match.Sim.DepositAt(cell) != null || !_plots.Add(cell))
            return;

        // A roof tucked under a wall would look like a second door on that wall.
        if (prop == Prop.Cottage && map.IsOccupied(new Cell(cell.X, cell.Y - 1)))
            return;

        int phase = b.Id + cell.X + 3 * cell.Y;
        var foot = SimConvert.ToWorld(cell.Center) + new Vector2(0, 10);

        if (prop != Prop.Mason)
        {
            _village.DrawTextureRect(_halo, new Rect2(foot - new Vector2(26, 13), new Vector2(52, 23)),
                false, new Color(0.26f, 0.15f, 0.07f, 0.55f));

            // Worn ground around the small buildings. Stay inside the tile, clear of nearby roads.
            for (int i = 0; i < 12; i++)
            {
                int dxStone = (phase + i * 7) % 27 - 14;
                int dyStone = (phase * 9 + i * 5) % 9 - 5;
                var color = i % 2 == 0 ? new Color(0.29f, 0.2f, 0.14f, 0.32f) : new Color(0.94f, 0.78f, 0.53f, 0.32f);
                _village.DrawRect(new Rect2(foot + new Vector2(dxStone, dyStone), new Vector2(4, 2)), color);
            }
        }

        if (prop == Prop.Mason)
        {
            float pace = Mathf.Sin(phase + _villageTime * 1.4f);
            foot += new Vector2(Mathf.Round(pace * 11), Mathf.Round(pace * 3));
        }

        int frame = (_villageFrame / 2 + phase) % ArtLayout.BuildingFrames;
        const int n = ArtLayout.VillageSize;
        var source = new Rect2(n * frame, (int)prop * n, n, n);
        var rect = new Rect2(foot - new Vector2(n / 2, n - 4), Vector2.One * n);
        _village.DrawTextureRectRegion(_props, rect, source);
        _village.DrawTextureRectRegion(_banners, rect, source, FactionColors.Get(b.FactionId));

        if (prop == Prop.Cottage || prop == Prop.Fire)
        {
            Vector2 start = prop == Prop.Cottage ? foot + new Vector2(6, -32) : foot + Vector2.Up * 14;
            BuildingView.DrawPlume(_village, _halo, start, _match.Wind, _villageTime + phase, 2.8f);

            if (prop == Prop.Fire)
            {
                for (int i = 0; i < 5; i++)
                {
                    float t = (_villageTime * 0.82f + phase * 0.1f + i * 0.2f) % 1;
                    var ember = start + new Vector2(4 * Mathf.Sin(i * 5 + t * 6), -t * 26) + _match.Wind * t * t;
                    _village.DrawRect(new Rect2(ember.Round(), Vector2.One * (1 + i % 2)),
                        _match.Lit(new Color(1, 0.74f - t * 0.42f, 0.12f, 1 - t)));
                }
            }
        }

        float glow = prop switch
        {
            Prop.Fire => 38 + 4 * Mathf.Sin(_villageTime * 8 + phase),
            Prop.Lamp => 31,
            Prop.Cottage => 24,
            Prop.Rubble => 20,
            Prop.Tent => 16,
            _ => 0
        };
        if (glow > 0)
            _litPlots.Add((rect, source, glow));
    }

    private void DrawVillageLights()
    {
        foreach (var (rect, source, radius) in _litPlots)
        {
            var center = rect.GetCenter() + Vector2.Down * 9;
            _villageLight.DrawTextureRect(_halo, new Rect2(center - Vector2.One * radius, Vector2.One * (2 * radius)),
                false, new Color(1, 0.48f, 0.15f, 0.56f));
            _villageLight.DrawTextureRectRegion(_windows, rect, source);
        }
    }
}
