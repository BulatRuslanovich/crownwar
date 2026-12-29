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
    private ShadowBatch _footings = null!;
    private ShadowBatch _soldiers = null!;
    private ShadowBatch _beasts = null!;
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

        _footings = new ShadowBatch(this, "Footings", Vector2.One, () => match.Disc.Texture);
        _soldiers = new ShadowBatch(this, "Soldiers", new Vector2(ArtLayout.UnitFrames, ArtLayout.UnitKinds.Length),
            () => match.UnitSheets.For(Colors.White));
        _beasts = new ShadowBatch(this, "Beasts", new Vector2(ArtLayout.UnitFrames, ArtLayout.BigKinds.Length),
            () => match.UnitSheets.For(Colors.White, big: true));

        ProcessPriority = 1; // After UnitsView has interpolated this frame's positions.
        FollowSun(1f / Follow);
    }

    public override void _Process(double delta)
    {
        FollowSun((float)delta);
        SelfModulate = new Color(0f, 0f, 0.05f, _alpha);
        _drawer.QueueRedraw();
        UpdateUnitShadows();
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

        _drawer.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void UpdateUnitShadows()
    {
        var shear = new Vector2(-_lean, _length);

        foreach (var view in _units.Views)
        {
            if (view.Lift > 0f)
            {
                float bob = view.Lift - ArtLayout.FlightAltitude(view.Unit.Type.Id);
                float span = (view.Art.Big ? 20f : 12f) * (1f - bob * 0.03f);
                var center = view.Feet + new Vector2(-_lean * view.Lift * 0.4f, 1f);
                AddEllipse(center, span, 0.4f);
                continue;
            }

            var cell = Sim.World.Cell.FromPosition(view.Unit.Position);
            var map = _match.Sim.Map;
            if (map.InBounds(cell) && map.GetTerrain(cell) == Sim.World.Terrain.Forest)
                AddEllipse(view.Feet + new Vector2(0, -12), 17, 1.15f, 0.65f);

            var art = view.Art;
            var feet = view.Feet + view.SpriteOffset;
            var contact = feet + Vector2.Down;
            AddEllipse(contact, art.Big ? 18 : 11, 0.45f, 0.38f);
            AddEllipse(contact, art.Big ? 14 : 8, 0.45f);

            // The quad is centred, while the sprite is anchored at the feet.
            var facing = view.FacingLeft ? Vector2.Left : Vector2.Right;
            var origin = feet + facing * (art.CellWidth / 2f - art.Feet.X) + shear * (art.CellHeight / 2f - art.Feet.Y);
            var batch = art.Big ? _beasts : _soldiers;
            batch.Add(origin, facing * art.CellWidth, shear * art.CellHeight, view.Frame, art.Row);
        }

        _footings.Flush();
        _soldiers.Flush();
        _beasts.Flush();
    }

    private void AddEllipse(Vector2 center, float radius, float aspect, float opacity = 1f)
    {
        float diameter = radius * 2;
        _footings.Add(center, Vector2.Right * diameter, Vector2.Down * (diameter * aspect), opacity: opacity);
    }
}
