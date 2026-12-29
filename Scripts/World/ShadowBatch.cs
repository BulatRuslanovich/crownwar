using System;
using Godot;

namespace Warcrown.World;

/// <summary>One instanced draw per shadow texture, regardless of how many soldiers are visible.</summary>
internal sealed class ShadowBatch
{
    private readonly InstanceBuffer2D _instances = new(new QuadMesh { Size = Vector2.One });
    private readonly MultiMeshInstance2D _node;
    private Func<Texture2D>? _loadTexture;

    public ShadowBatch(CanvasGroup parent, string name, Vector2 grid, Func<Texture2D> loadTexture)
    {
        _loadTexture = loadTexture;
        var shader = new ShaderMaterial { Shader = GD.Load<Shader>("res://Scripts/World/Shadow.gdshader") };
        shader.SetShaderParameter("grid", grid);

        _node = new MultiMeshInstance2D { Name = name, Multimesh = _instances.Mesh, Material = shader };
        parent.AddChild(_node);
    }

    public void Add(Vector2 center, Vector2 xAxis, Vector2 yAxis, int frame = 0, int row = 0, float opacity = 1f)
    {
        // Avoid baking an entire sheet until the first matching unit enters the viewport.
        if (_loadTexture != null)
        {
            _node.Texture = _loadTexture();
            _loadTexture = null;
        }

        _instances.Add(center, xAxis, yAxis, new Vector4(frame, row, opacity, 0));
    }

    public void Flush() => _instances.Flush();
}
