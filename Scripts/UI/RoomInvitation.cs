using Godot;
using Warcrown.Online;

namespace Warcrown.UI;

internal static class RoomInvitation
{
    public static void AddTo(Control rows, int index, RoomAddress room)
    {
        var button = new Button
        {
            Name = "RoomInvitation",
            Flat = true,
            Icon = Icons.Glyph(Icons.Symbol.Copy),
            TooltipText = rows.Tr("NET_COPY_INVITE"),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
        };
        button.AddThemeColorOverride("font_color", new Color("ffda91"));
        rows.AddChild(button);
        rows.MoveChild(button, index);

        void ShowCode() => button.Text = string.Format(rows.Tr("NET_ROOM_INVITE"), room.DisplayCode);

        ShowCode();
        Tween? feedback = null;
        button.Pressed += () =>
        {
            DisplayServer.ClipboardSet(room.Invitation);
            button.Text = rows.Tr("NET_ROOM_COPIED");
            feedback?.Kill();
            feedback = button.CreateTween();
            feedback.TweenInterval(1.5);
            feedback.TweenCallback(Callable.From(ShowCode));
        };
    }
}
