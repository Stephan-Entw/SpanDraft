using Avalonia;
using Avalonia.Controls;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.Views;

/// <summary>
/// A section at a glance: its framed technical drawing above the table of its values. The section library and the CAD
/// import show their sections with it, so both look the same.
/// </summary>
public partial class SectionSummaryView : UserControl
{
    public static readonly StyledProperty<SectionPreviewGeometry?> GeometryProperty =
        AvaloniaProperty.Register<SectionSummaryView, SectionPreviewGeometry?>(nameof(Geometry));
    public static readonly StyledProperty<SectionPropertiesView?> PropertiesProperty =
        AvaloniaProperty.Register<SectionSummaryView, SectionPropertiesView?>(nameof(Properties));
    public static readonly StyledProperty<string?> HighlightedParameterProperty =
        AvaloniaProperty.Register<SectionSummaryView, string?>(nameof(HighlightedParameter));
    public static readonly StyledProperty<ResultPresentationOptions> PresentationProperty =
        AvaloniaProperty.Register<SectionSummaryView, ResultPresentationOptions>(nameof(Presentation), ResultPresentationOptions.Default);
    public static readonly StyledProperty<bool> ShowDrawingProperty =
        AvaloniaProperty.Register<SectionSummaryView, bool>(nameof(ShowDrawing), true);
    public static readonly StyledProperty<bool> ShowValuesProperty =
        AvaloniaProperty.Register<SectionSummaryView, bool>(nameof(ShowValues), true);

    /// <summary>Upper bound of the drawing height: compact shapes (circle, hollow sections) would otherwise grow with the pane width.</summary>
    private const double MaxDrawingHeight = 220;
    private const double MinDrawingHeight = 182;

    public SectionSummaryView() => InitializeComponent();

    public SectionPreviewGeometry? Geometry { get => GetValue(GeometryProperty); set => SetValue(GeometryProperty, value); }
    public SectionPropertiesView? Properties { get => GetValue(PropertiesProperty); set => SetValue(PropertiesProperty, value); }
    public string? HighlightedParameter { get => GetValue(HighlightedParameterProperty); set => SetValue(HighlightedParameterProperty, value); }
    /// <summary>Units, significant digits and notation of the dimension labels.</summary>
    public ResultPresentationOptions Presentation { get => GetValue(PresentationProperty); set => SetValue(PresentationProperty, value); }
    public bool ShowDrawing { get => GetValue(ShowDrawingProperty); set => SetValue(ShowDrawingProperty, value); }
    public bool ShowValues { get => GetValue(ShowValuesProperty); set => SetValue(ShowValuesProperty, value); }

    /// <summary>The drawing takes the height that the other content of the pane leaves free, so the pane does not scroll
    /// while there is room; below its minimum the pane scrolls instead of shrinking the technical drawing further.</summary>
    internal void FitDrawing(ScrollViewer scroll, Control body)
    {
        if (scroll.Viewport.Height <= 0) return;
        double others = body.Bounds.Height - Drawing.Bounds.Height;
        if (Drawing.HeightAtFullWidth(Drawing.Bounds.Width) is not { } natural) return;
        // Never higher than the full width needs (values and storage follow directly), never below what the control can draw.
        double height = Math.Floor(Math.Max(MinDrawingHeight, Math.Min(MaxDrawingHeight, Math.Min(natural, scroll.Viewport.Height - others))));
        if (Math.Abs(Drawing.Height - height) >= 1) Drawing.Height = height;
    }
}
