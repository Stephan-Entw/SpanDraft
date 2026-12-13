using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace SpanDraft.Desktop.Controls;

internal static class EditorMotion
{
    internal static readonly TimeSpan Highlight = TimeSpan.FromMilliseconds(500);
    internal static readonly TimeSpan Row = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan Enter = TimeSpan.FromMilliseconds(150);
    internal static readonly TimeSpan Exit = TimeSpan.FromMilliseconds(100);

    // One callback per frame, even when a batch of values changes together.
    internal static void Run(Control owner, TimeSpan duration, Action<double> apply)
    {
        if (TopLevel.GetTopLevel(owner) is not { } window)
        {
            apply(1);
            return;
        }
        var start = Stopwatch.GetTimestamp();
        apply(0);
        window.RequestAnimationFrame(Frame);

        void Frame(TimeSpan _)
        {
            var progress = owner.IsEffectivelyVisible
                ? Math.Min(1, Stopwatch.GetElapsedTime(start) / duration) : 1;
            apply(progress);
            if (progress < 1) window.RequestAnimationFrame(Frame);
        }
    }

    internal static double Remaining(double progress) => Math.Pow(1 - progress, 3);

    internal static void Open(Popup popup)
    {
        if (popup.Child is not Control child) return;
        var transform = new MatrixTransform();
        child.RenderTransformOrigin = RelativePoint.TopLeft;
        child.RenderTransform = transform;
        Run(child, Enter, progress =>
        {
            if (child.RenderTransform != transform) return;
            var remaining = Remaining(progress);
            var anchor = Math.Clamp(child.Bounds.Width / 2 - popup.HorizontalOffset, 0, child.Bounds.Width);
            var scale = 1 - .02 * remaining;
            transform.Matrix = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(anchor * (1 - scale), -6 * remaining);
            child.Opacity = 1 - remaining;
            if (progress == 1) child.RenderTransform = null;
        });
    }

    /// <summary>A flyout beside its row slides out of it.</summary>
    internal static void OpenBeside(Popup popup)
    {
        if (popup.Child is not Control child) return;
        var move = new TranslateTransform();
        child.RenderTransform = move;
        Run(child, Enter, progress =>
        {
            if (child.RenderTransform != move) return;
            var remaining = Remaining(progress);
            move.X = -10 * remaining;
            child.Opacity = 1 - remaining;
            if (progress == 1) child.RenderTransform = null;
        });
    }

    internal static void SetOpen(Popup popup, bool show)
    {
        if (!show && popup.IsOpen && PanelMotion.Enabled && popup.Child is Control child)
            FadeCopy(child, Exit);
        popup.IsOpen = show;
    }

    // The real row or popup leaves the input and focus trees immediately.
    internal static void FadeCopy(Control source, TimeSpan duration)
    {
        if (!source.IsEffectivelyVisible || source.Bounds.Width <= 0 || source.Bounds.Height <= 0 ||
            OverlayLayer.GetOverlayLayer(source) is not { } layer ||
            source.TranslatePoint(default, layer) is not { } position ||
            TopLevel.GetTopLevel(source) is not { } window) return;

        var size = source.Bounds.Size;
        var scale = window.RenderScaling;
        var pixels = PixelSize.FromSize(size, scale);
        if (pixels.Width <= 0 || pixels.Height <= 0) return;
        var bitmap = new RenderTargetBitmap(pixels, new Vector(96 * scale, 96 * scale));
        try { bitmap.Render(source); }
        catch (InvalidOperationException)
        {
            // A detached visual may already have lost its renderer during shutdown.
            bitmap.Dispose();
            return;
        }
        var move = new TranslateTransform();
        var copy = new Image
        {
            Source = bitmap, Width = size.Width, Height = size.Height,
            IsHitTestVisible = false, RenderTransform = move
        };
        Canvas.SetLeft(copy, position.X);
        Canvas.SetTop(copy, position.Y);
        layer.Children.Add(copy);
        Run(layer, duration, progress =>
        {
            copy.Opacity = 1 - progress;
            move.Y = -5 * progress;
            if (progress < 1) return;
            layer.Children.Remove(copy);
            copy.Source = null;
            bitmap.Dispose();
        });
    }
}
