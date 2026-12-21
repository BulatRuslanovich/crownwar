using Godot;
using Warcrown.Buildings;
using Warcrown.Core;
using Warcrown.Units;

namespace Warcrown.World;

/// <summary>
/// Shadows of buildings and units cast by the sun: each picture's silhouette laid on the ground behind it and sheared
/// to the side the sun shines from. The sun crosses the sky with the day, so shadows swing from the west in the morning
/// to the east in the evening and are longest at dawn and dusk; at night only faint moon shadows stay. Drawn as one
/// group under the actors, so overlapping shadows do not darken each other and nobody's shadow falls on a roof. A flyer
/// casts a soft blot on the ground below it instead, thrown aside by the sun the higher it flies.
/// </summary>
public partial class ShadowsView : CanvasGroup
{
    private const float DayAlpha = 0.3f;
    private const float NightAlpha = 0.12f;
    /// <summary>How quickly a shadow follows the sun (smoothing over the day's steps and the dusk).</summary>
    private const float Follow = 0.8f;

    private MatchController _match = null!;
    private UnitsView _units = null!;
    private BuildingsView _buildings = null!;
    private Node2D _drawer = null!;
    private float _lean = -0.6f;
    private float _length = 0.55f;
    private float _alpha = DayAlpha;

    public void Initialize(MatchController match, UnitsView units, BuildingsView buildings)
    {
        _match = match;
        _units = units;
        _buildings = buildings;
        _drawer = new Node2D { Name = "Silhouettes" };
        _drawer.Draw += DrawShadows;
        AddChild(_drawer);
        FollowSun(1f / Follow);
    }

    public override void _Process(double delta)
    {
        FollowSun((float)delta);
        SelfModulate = new Color(0f, 0f, 0.05f, _alpha);
        _drawer.QueueRedraw();
    }

    private void FollowSun(float delta)
    {
        var sim = _match.Sim;
        float day = sim.DayProgress;
        // Morning: the sun in the east throws shadows west (left); evening the other way. Long when the sun is low.
        float lean = (day - 0.5f) * 1.8f;
        float length = 0.35f + 0.4f * Mathf.Abs(2f * day - 1f);
        float alpha = Mathf.Lerp(DayAlpha, NightAlpha, _match.NightAmount);
        float k = Smoothing.Factor(Follow, delta);
        // Moon shadows shorten and turn towards sunrise before the day begins.
        if (sim.IsNight)
        {
            float advance = 1f - Mathf.Clamp(sim.SecondsToDayNightChange / sim.Rules.NightSeconds, 0f, 1f);
            lean = Mathf.Lerp(0.9f, -0.9f, advance);
            length = 0.75f - 0.43f * Mathf.Sin(advance * Mathf.Pi);
        }
        _lean = Mathf.Lerp(_lean, lean, k);
        _length = Mathf.Lerp(_length, length, k);
        _alpha = Mathf.Lerp(_alpha, alpha, k);
    }

    private void DrawShadows()
    {
        var shear = new Vector2(-_lean, _length);
        foreach (var view in _buildings.Views)
        {
            if (!view.Visible)
                continue;
            var (body, team, frame, size) = view.Picture;
            var region = new Rect2(frame * size.X, 0, size.X, size.Y);
            var rect = new Rect2(-size.X / 2f, -size.Y, size.X, size.Y);
            // A footing of shade where the walls meet the ground (a mine's rocks bring their own), then the cast shadow.
            if (!view.Building.Type.IsMine)
            {
                float half = view.Building.Type.Size * SimConvert.TileSize / 2f;
                _drawer.DrawSetTransform(view.Position + new Vector2(0, -4), 0f, new Vector2(1f, 0.3f));
                _match.Disc.Draw(_drawer, Vector2.Zero, half + 4f, Colors.Black);
            }
            _drawer.DrawSetTransformMatrix(new Transform2D(Vector2.Right, shear, view.Position));
            _drawer.DrawTextureRectRegion(body, rect, region, Colors.Black);
            _drawer.DrawTextureRectRegion(team, rect, region, Colors.Black);
        }
        // All the footings, then all the silhouettes (from one sheet): black on black in one group, the order does not
        // show, and the renderer batches each pass instead of switching for every soldier.
        foreach (var view in _units.Views)
        {
            if (view.Lift > 0f)
            {
                // Far below a flyer: a blot the size of its wingspan, shrinking a little as it rises on a beat.
                float span = (view.Art.Big ? 20f : 12f) * (1f - (view.Lift - ArtLayout.FlightAltitude(view.Unit.Type.Id)) * 0.03f);
                _drawer.DrawSetTransform(view.Feet + new Vector2(-_lean * view.Lift * 0.4f, 1f), 0f, new Vector2(1f, 0.4f));
                _match.Disc.Draw(_drawer, Vector2.Zero, span, Colors.Black);
                continue;
            }
            var cell = Sim.World.Cell.FromPosition(view.Unit.Position);
            if (_match.Sim.Map.InBounds(cell) && _match.Sim.Map.GetTerrain(cell) == Sim.World.Terrain.Forest)
            {
                // In the shared shadow group overlaps do not accumulate into black patches.
                _drawer.DrawSetTransform(view.Feet + new Vector2(0, -12), 0f, new Vector2(1f, 1.15f));
                _match.Disc.Draw(_drawer, Vector2.Zero, 17f, new Color(0, 0, 0, 0.65f));
            }
            _drawer.DrawSetTransform(view.Feet + view.SpriteOffset + new Vector2(0, 1f), 0f, new Vector2(1f, 0.45f));
            _match.Disc.Draw(_drawer, Vector2.Zero, view.Art.Big ? 18f : 11f, new Color(0, 0, 0, 0.38f));
            _match.Disc.Draw(_drawer, Vector2.Zero, view.Art.Big ? 14f : 8f, Colors.Black);
        }
        for (int sheet = 0; sheet < 2; sheet++)
        {
            bool big = sheet == 1;
            var silhouettes = _match.UnitSheets.For(Colors.White, big);
            foreach (var view in _units.Views)
            {
                if (view.Art.Big != big || view.Lift > 0f)
                    continue;
                var art = view.Art;
                int w = art.CellWidth, h = art.CellHeight;
                var feet = view.Feet + view.SpriteOffset;
                var region = new Rect2(view.Frame * w, art.Row * h, w, h);
                var rect = new Rect2(-art.Feet.X, -art.Feet.Y, w, h);
                _drawer.DrawSetTransformMatrix(new Transform2D(view.FacingLeft ? Vector2.Left : Vector2.Right, shear, feet));
                _drawer.DrawTextureRectRegion(silhouettes, rect, region, Colors.Black);
            }
        }
        _drawer.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
