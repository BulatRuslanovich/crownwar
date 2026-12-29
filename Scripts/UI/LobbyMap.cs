using Godot;
using Warcrown.Core;
using Warcrown.Net;
using Warcrown.Sim.Net;
using Warcrown.Sim.World;

namespace Warcrown.UI;

/// <summary>Same generation and parchment colours as play. Only the small overlays change when slots are swapped.</summary>
public partial class LobbyMap : Control
{
    private MapDefinition? _map;
    private ImageTexture? _terrain;
    private NetSession _session = null!;
    private (int Seed, int Players, int Mode, int Preset) _key;

    public void ShowWorld(NetSession session, int players)
    {
        _session = session;
        var key = (session.MapSeed, players, (int)session.Mode, (int)session.Options.Preset);

        if (_map == null || _key != key)
        {
            _key = key;
            _map = MapGenerator.Generate(session.MapSeed, players, session.Mode, session.Options.Preset);
            _terrain?.Dispose();
            _terrain = Minimap.TerrainTexture(_map.Grid, _map.BiomeAt);
            TextureFilter = TextureFilterEnum.Nearest;
        }

        QueueRedraw();
    }

    public override void _ExitTree() => _terrain?.Dispose();

    public override void _Draw()
    {
        if (_map == null || _terrain == null)
            return;

        float width = Mathf.Min(Size.X, Size.Y) - 8;
        var at = (Size - Vector2.One * width) / 2;

        Vector2 Point(Cell cell) => at + new Vector2(cell.X + 1.5f, cell.Y + 1.5f) * width / _map.Grid.Width;

        var box = new Rect2(at, Vector2.One * width);
        DrawRect(box.Grow(4), new Color("ad854a"));
        DrawRect(box.Grow(3), UiPalette.Outline);
        DrawTextureRect(_terrain, box, false);

        foreach (var ore in _map.Deposits)
        {
            DrawCircle(Point(ore.Anchor), 3, UiPalette.Outline);
            DrawCircle(Point(ore.Anchor), 2, UiPalette.Gold);
        }

        foreach (var fort in _map.FortAnchors)
            DrawRect(new Rect2(Point(fort) - Vector2.One * 3, Vector2.One * 6), UiPalette.Outline);

        if (_map.Citadel is { } citadel)
        {
            DrawCircle(Point(citadel), 7, UiPalette.Outline);
            DrawCircle(Point(citadel), 5, Colors.White);
        }

        if (_session.Options.HideStarts)
            return;

        foreach (var slot in _session.Slots)
        {
            if (slot.Kind == NetSlotKind.Empty || slot.Position >= _map.StartPositions.Count)
                continue;

            var center = Point(_map.StartPositions[slot.Position]);
            DrawCircle(center, 12, UiPalette.Outline);
            DrawCircle(center, 10, FactionColors.Swatch(slot.Color).Darkened(0.18f));
            DrawString(ThemeDB.FallbackFont, center + new Vector2(-9, 5), (slot.Position + 1).ToString(),
                HorizontalAlignment.Center, 18, 14, Colors.White);
        }
    }
}
