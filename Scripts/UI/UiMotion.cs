using Godot;

namespace Warcrown.UI;

/// <summary>Small eased motions that make the interface feel alive: panels fading in, buttons giving under the finger.</summary>
public static class UiMotion
{
    /// <summary>Keep a centred dialog within its backdrop when the UI scale exceeds the available space.</summary>
    public static void FitDialog(CenterContainer center)
    {
        var backdrop = center.GetParent<Control>();

        void Fit()
        {
            if (center.Size.X <= 0 || center.Size.Y <= 0 || backdrop.Size.X <= 12 || backdrop.Size.Y <= 12)
                return;

            center.PivotOffset = center.Size / 2;
            var available = (backdrop.Size - Vector2.One * 12) / center.Size;
            center.Scale = Vector2.One * Mathf.Min(1f, Mathf.Min(available.X, available.Y));
        }

        backdrop.Resized += Fit;
        center.Resized += Fit;
        Fit();
    }

    /// <summary>Fit a top-anchored HUD panel without moving its anchor as its text or the UI scale changes.</summary>
    public static void FitOverlay(Control panel, float anchor = 0.5f, float widthFraction = 1f)
    {
        var viewport = panel.GetViewport();

        void Fit()
        {
            var size = viewport.GetVisibleRect().Size;
            if (panel.Size.X <= 0 || panel.Size.Y <= 0 || size.X <= 16 || size.Y <= panel.Position.Y + 8)
                return;

            panel.PivotOffset = new Vector2(panel.Size.X * anchor, 0);

            float scale = Mathf.Min((size.X - 16) * widthFraction / panel.Size.X, (size.Y - panel.Position.Y - 8) / panel.Size.Y);
            panel.Scale = Vector2.One * Mathf.Min(1, scale);
        }

        panel.Resized += Fit;
        viewport.SizeChanged += Fit;
        panel.TreeExiting += () => viewport.SizeChanged -= Fit;
        Fit();
    }

    /// <summary>The panel appears out of nothing instead of popping into view.</summary>
    public static void FadeIn(CanvasItem item, double seconds = 0.18)
    {
        item.Modulate = item.Modulate with { A = 0f };
        item.CreateTween().TweenProperty(item, "modulate:a", 1f, seconds).SetEase(Tween.EaseType.Out);
    }

    /// <summary>A pressed button sinks a little (about its middle) and springs back when let go.</summary>
    public static void Squeeze(Control control, bool down)
    {
        control.PivotOffset = control.Size / 2f;
        var tween = control.CreateTween();

        if (down)
            tween.TweenProperty(control, "scale", new Vector2(0.94f, 0.94f), 0.05).SetEase(Tween.EaseType.Out);
        else
            tween.TweenProperty(control, "scale", Vector2.One, 0.18).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    /// <summary>A quick swell and settle, to draw the eye to a number that just jumped.</summary>
    public static void Pulse(Control control, float size = 1.18f)
    {
        control.PivotOffset = control.Size / 2f;
        control.Scale = new Vector2(size, size);
        control.CreateTween().TweenProperty(control, "scale", Vector2.One, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }
}
