using System.Collections.Generic;
using Godot;
using Warcrown.Buildings;
using Warcrown.Core;
using Warcrown.World;

namespace Warcrown.Units;

/// <summary>At map scale, draw ground troops in Y order, splitting at every visible building's feet.</summary>
internal sealed class OverviewBatches
{
    private readonly UnitsView _parent;
    private readonly BuildingsView _buildings;
    private readonly List<float> _cuts = new();
    private readonly List<UnitView> _troops = new();
    private readonly List<(MultiMeshInstance2D Node, InstanceBuffer2D Instances)> _bands = new();
    private int _activeBands;
    private readonly QuadMesh _quad = new() { Size = Vector2.One };
    private readonly ShaderMaterial _material = new() { Shader = GD.Load<Shader>("res://Scripts/Units/Overview.gdshader") };

    public OverviewBatches(UnitsView parent, BuildingsView buildings)
    {
        _parent = parent;
        _buildings = buildings;
        _material.SetShaderParameter("soldiers", GD.Load<Texture2D>(Sprites.Units(false)));
        _material.SetShaderParameter("masks", GD.Load<Texture2D>(Sprites.Units(false, "_team")));
        _material.SetShaderParameter("beasts", GD.Load<Texture2D>(Sprites.Units(true)));
        _material.SetShaderParameter("beast_masks", GD.Load<Texture2D>(Sprites.Units(true, "_team")));
        _material.SetShaderParameter("layout_size", new Vector3(ArtLayout.UnitFrames, ArtLayout.UnitKinds.Length, ArtLayout.BigKinds.Length));
    }

    public void Add(UnitView view) => _troops.Add(view);

    public void Flush(Color light)
    {
        int used = 0;

        if (_troops.Count > 0)
        {
            _cuts.Clear();

            foreach (var building in _buildings.Views)
                if (building.Visible)
                    _cuts.Add(building.Position.Y);

            _cuts.Sort();
            _troops.Sort(static (a, b) => a.Feet.Y == b.Feet.Y
                ? a.Unit.Id.CompareTo(b.Unit.Id) : a.Feet.Y.CompareTo(b.Feet.Y));

            int start = 0;

            foreach (float cut in _cuts)
            {
                int end = start;

                while (end < _troops.Count && _troops[end].Feet.Y < cut)
                    end++;

                if (end > start)
                    DrawBand(used++, start, end, light);

                start = end;
            }

            if (start < _troops.Count)
                DrawBand(used++, start, _troops.Count, light);

            _troops.Clear();
        }

        for (int i = used; i < _activeBands; i++)
            _bands[i].Node.Hide();

        _activeBands = used;
    }

    private void DrawBand(int index, int start, int end, Color light)
    {
        if (index == _bands.Count)
        {
            var buffer = new InstanceBuffer2D(_quad, useColors: true);
            var node = new MultiMeshInstance2D { Material = _material, Multimesh = buffer.Mesh };
            _parent.AddChild(node);
            _parent.MoveChild(node, 0); // Keep health bars above units at the same Y.
            _bands.Add((node, buffer));
        }

        var (band, instances) = _bands[index];
        if (index >= _activeBands)
            band.Show();

        var origin = new Vector2(0, _troops[start].Feet.Y);
        band.Position = origin;

        for (int i = start; i < end; i++)
        {
            var view = _troops[i];
            var art = view.Art;
            var size = new Vector2(art.CellWidth, art.CellHeight);
            var center = view.Feet - origin + view.SpriteOffset + size * 0.5f - (Vector2)art.Feet;
            var x = view.FacingLeft ? Vector2.Left : Vector2.Right;

            // The sign selects the sheet. Use one-based cells so the first frame also has a sign.
            int cell = art.Row * ArtLayout.UnitFrames + view.Frame + 1;
            var team = FactionColors.Get(view.Unit.FactionId);
            var data = new Vector4(team.R, team.G, team.B, art.Big ? -cell : cell);
            instances.Add(center, x * size.X, Vector2.Down * size.Y, data, view.Tint * light);
        }

        instances.Flush();
    }
}
