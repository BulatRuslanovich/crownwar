using System;
using Godot;

namespace Warcrown.World;

/// <summary>Collects 2D transforms and shader data for a single MultiMesh upload per frame.</summary>
internal sealed class InstanceBuffer2D
{
    private const int TransformFloats = 8;
    private const int VectorFloats = 4;
    private readonly bool _useColors;
    private readonly int _stride;

    private float[] _buffer = Array.Empty<float>();
    private int _visibleCount;
    private int _count;

    public MultiMesh Mesh { get; }

    public InstanceBuffer2D(QuadMesh quad, bool useColors = false)
    {
        _useColors = useColors;
        _stride = TransformFloats + VectorFloats + (useColors ? VectorFloats : 0);
        Mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform2D,
            UseColors = useColors,
            UseCustomData = true,
            Mesh = quad,
        };
    }

    public void Add(Vector2 center, Vector2 xAxis, Vector2 yAxis, Vector4 data, Color tint = default)
    {
        int i = _count * _stride;
        if (i == _buffer.Length)
        {
            int capacity = Math.Max(16, 2 * _count);
            Array.Resize(ref _buffer, capacity * _stride);
            Mesh.InstanceCount = capacity;
            _visibleCount = -1;
        }

        // Godot stores two padded rows, then the optional color and four shader values.
        _buffer[i] = xAxis.X;
        _buffer[i + 1] = yAxis.X;
        _buffer[i + 3] = center.X;
        _buffer[i + 4] = xAxis.Y;
        _buffer[i + 5] = yAxis.Y;
        _buffer[i + 7] = center.Y;

        i += TransformFloats;
        if (_useColors)
        {
            _buffer[i] = tint.R;
            _buffer[i + 1] = tint.G;
            _buffer[i + 2] = tint.B;
            _buffer[i + 3] = tint.A;
            i += VectorFloats;
        }

        _buffer[i] = data.X;
        _buffer[i + 1] = data.Y;
        _buffer[i + 2] = data.Z;
        _buffer[i + 3] = data.W;
        _count++;
    }

    public void Flush()
    {
        if (_count > 0)
            Mesh.Buffer = _buffer;

        if (_visibleCount != _count)
            Mesh.VisibleInstanceCount = _visibleCount = _count;

        _count = 0;
    }
}
