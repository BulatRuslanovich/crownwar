using System;
using Godot;

namespace Warcrown.World;

/// <summary>One instanced draw per shadow texture, regardless of how many soldiers are visible.</summary>
internal sealed class ShadowBatch
{
    // Godot stores a 2D transform as two padded rows, followed here by four custom floats.
    private const int Stride = 12;
    private readonly MultiMesh _mesh;
    private readonly MultiMeshInstance2D _node;
    private float[] _buffer = Array.Empty<float>();
    private int _count;

    public ShadowBatch(CanvasGroup parent, string name, Vector2 grid)
    {
        _mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform2D,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One },
        };

        var shader = new ShaderMaterial { Shader = GD.Load<Shader>("res://Scripts/World/Shadow.gdshader") };
        shader.SetShaderParameter("grid", grid);

        _node = new MultiMeshInstance2D { Name = name, Multimesh = _mesh, Material = shader };
        parent.AddChild(_node);
    }

    public void Add(Vector2 center, Vector2 xAxis, Vector2 yAxis, int frame = 0, int row = 0, float opacity = 1f)
    {
        int i = _count * Stride;

        if (i == _buffer.Length)
        {
            int capacity = Math.Max(16, 2 * _count);
            Array.Resize(ref _buffer, capacity * Stride);
            _mesh.InstanceCount = capacity;
        }

        _buffer[i] = xAxis.X;
        _buffer[i + 1] = yAxis.X;
        _buffer[i + 3] = center.X;
        _buffer[i + 4] = xAxis.Y;
        _buffer[i + 5] = yAxis.Y;
        _buffer[i + 7] = center.Y;

        _buffer[i + 8] = frame;
        _buffer[i + 9] = row;
        _buffer[i + 10] = opacity;
        _count++;
    }

    public void Flush(Texture2D texture)
    {
        if (_count > 0)
        {
            _node.Texture ??= texture;
            _mesh.Buffer = _buffer;
        }

        _mesh.VisibleInstanceCount = _count;
        _count = 0;
    }
}
