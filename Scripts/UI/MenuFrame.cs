using Godot;

namespace Warcrown.UI;

/// <summary>Brass inlay on the menu frames. Draw in logical pixels so corners stay crisp at any panel size.</summary>
public partial class MenuFrame : PanelContainer
{
    private static readonly Color Brass = new("947044");
    private static readonly Color Light = new("e4bf79");
    private static readonly Color Recess = new("080c12");

    public override void _Ready()
    {
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/UI/Cloth.gdshader") };
        Theme ??= GD.Load<Theme>("res://Assets/UI/menu_theme.tres");
        if (GetParent() is CenterContainer center)
            UiMotion.FitDialog(center);
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.One * 7, Size - Vector2.One * 14), new Color("5b4935"), false, 1);
        foreach (int x in new[] { -1, 1 })
        foreach (int y in new[] { -1, 1 })
        {
            var corner = new Vector2(x > 0 ? 3 : Size.X - 3, y > 0 ? 3 : Size.Y - 3);
            DrawLine(corner, corner + new Vector2(x * 35, 0), Brass, 4);
            DrawLine(corner, corner + new Vector2(0, y * 35), Brass, 4);
            DrawLine(corner + new Vector2(0, y * 21), corner + new Vector2(x * 21, 0), Brass, 2);
            Diamond(corner + new Vector2(x * 7, y * 7), 5, Recess);
            Diamond(corner + new Vector2(x * 7, y * 7), 3, Light);
        }

        foreach (float y in new[] { 7f, Size.Y - 7 })
        {
            var center = new Vector2(Size.X / 2, y);
            DrawLine(center - Vector2.Right * 52, center + Vector2.Right * 52, Brass, 1);
            Diamond(center, 7, Recess);
            Diamond(center, 5, Light);
            Diamond(center, 3, Brass);
            Diamond(center - Vector2.Right * 14, 2, Light);
            Diamond(center + Vector2.Right * 14, 2, Light);
        }
    }

    private void Diamond(Vector2 at, float radius, Color color) =>
        DrawColoredPolygon(new[] { at + Vector2.Up * radius, at + Vector2.Right * radius,
            at + Vector2.Down * radius, at + Vector2.Left * radius }, color);
}
