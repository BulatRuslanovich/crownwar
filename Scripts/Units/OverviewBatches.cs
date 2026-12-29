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
    private readonly List<MultiMeshInstance2D> _bands = new();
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

        for (int i = used; i < _bands.Count; i++)
            _bands[i].Hide();
    }

    private void DrawBand(int index, int start, int end, Color light)
    {
        if (index == _bands.Count)
        {
            var node = new MultiMeshInstance2D
            {
                Material = _material,
                Multimesh = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform2D,
                    UseColors = true,
                    UseCustomData = true,
                    Mesh = _quad,
                },
            };
            _parent.AddChild(node);
            _parent.MoveChild(node, 0); // bars at the same Y go above the batch
            _bands.Add(node);
        }

        var band = _bands[index];
        band.Show();

        var origin = new Vector2(0, _troops[start].Feet.Y);
        band.Position = origin;

        var mesh = band.Multimesh;
        if (mesh.InstanceCount < end - start)
            mesh.InstanceCount = Mathf.NearestPo2(end - start);

        mesh.VisibleInstanceCount = end - start;

        for (int i = start; i < end; i++)
        {
            var view = _troops[i];
            var art = view.Art;
            var size = new Vector2(art.CellWidth, art.CellHeight);
            var center = view.Feet - origin + view.SpriteOffset + size * 0.5f - (Vector2)art.Feet;
            var x = view.FacingLeft ? Vector2.Left : Vector2.Right;
            mesh.SetInstanceTransform2D(i - start, new Transform2D(x * size.X, Vector2.Down * size.Y, center));
            mesh.SetInstanceColor(i - start, view.Tint * light);

            // The sign selects the sheet. Offset by one so the sign also distinguishes the first frame.
            int cell = art.Row * ArtLayout.UnitFrames + view.Frame + 1;
            mesh.SetInstanceCustomData(i - start, FactionColors.Get(view.Unit.FactionId) with { A = art.Big ? -cell : cell });
        }
    }
}
