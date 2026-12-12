using Avalonia;
using Avalonia.Controls;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Controls;

/// <summary>Clips the full-width panel as the drawing column grows. Children after the panel form the strip.</summary>
public sealed class PanelHost : Grid
{
    public static readonly StyledProperty<double> TargetWidthProperty =
        AvaloniaProperty.Register<PanelHost, double>(nameof(TargetWidth));
    internal static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<PanelHost, double>(nameof(Progress), 1);
    private const double Strip = EditorViewModel.CollapsedPanelWidth;
    private double _expandedWidth;
    private ScrollViewer? _body;

    public double TargetWidth { get => GetValue(TargetWidthProperty); set => SetValue(TargetWidthProperty, value); }
    internal double Progress => GetValue(ProgressProperty);

    protected override void OnLoaded(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (PanelMotion.Enabled) Transitions = PanelMotion.SlidePanel();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TargetWidthProperty)
        {
            if (TargetWidth > Strip) _expandedWidth = TargetWidth;
            SetValue(ProgressProperty, TargetWidth > Strip ? 1d : 0d);
            UpdateFrame();
        }
        else if (change.Property == ProgressProperty) UpdateFrame();
    }

    private void UpdateFrame()
    {
        Width = Strip + (_expandedWidth - Strip) * Progress;
        if (Children.Count == 0) return;
        var panel = Children[0];
        panel.Width = _expandedWidth;
        panel.IsVisible = Progress > 0;
        var opening = TargetWidth > Strip;
        panel.IsHitTestVisible = opening;
        // On close, the moving edge alone reveals the drawing. Only stagger the opening.
        panel.Opacity = opening ? Math.Clamp((Progress - .1) / .6, 0, 1) : 1;
        _body ??= panel.FindControl<ScrollViewer>(GetColumn(this) == 0 ? "ModelScroll" : "ResultsScroll");
        if (_body is not null) _body.Opacity = opening ? Math.Clamp((Progress - .45) / .5, 0, 1) : 1;
        for (var i = 1; i < Children.Count; i++)
        {
            var strip = Children[i];
            strip.IsVisible = Progress < .3;
            strip.Opacity = Math.Max(0, 1 - Progress / .3);
            strip.IsHitTestVisible = TargetWidth == Strip;
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Keep the panel's inner edge aligned with the drawing throughout the slide.
        var left = GetColumn(this) == 0;
        if (Children[0].IsVisible)
            Children[0].Arrange(new Rect(left ? finalSize.Width - _expandedWidth : 0, 0, _expandedWidth, finalSize.Height));
        for (var i = 1; i < Children.Count; i++)
            Children[i].Arrange(new Rect(left ? 0 : finalSize.Width - Strip, 0, Strip, finalSize.Height));
        return finalSize;
    }
}
