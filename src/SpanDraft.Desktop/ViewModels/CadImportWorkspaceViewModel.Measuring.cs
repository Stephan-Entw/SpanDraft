using System.Globalization;
using Avalonia;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// Measuring at the elements of the drawing. A measurement only informs: it changes neither the drawing nor the selection, is no
/// step to take back and ends with the next one, with another tool or when the drawing changes.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    // The first point of a distance, what the next click would measure and what the last one did.
    private Point? measuredFrom;
    private CadMeasure? sought, measured;

    public ActionCommand MeasurePointsCommand { get; private set; } = null!;
    public ActionCommand MeasureLineCommand { get; private set; } = null!;
    public ActionCommand MeasureRadiusCommand { get; private set; } = null!;

    private void CreateMeasuringCommands()
    {
        MeasurePointsCommand = new ActionCommand(() => SetMode(CadImportTool.MeasurePoints), () => HasDrawing);
        MeasureLineCommand = new ActionCommand(() => SetMode(CadImportTool.MeasureLine), () => HasDrawing);
        MeasureRadiusCommand = new ActionCommand(() => SetMode(CadImportTool.MeasureRadius), () => HasDrawing);
    }

    private void RefreshMeasuringCommands()
    {
        MeasurePointsCommand.Refresh(); MeasureLineCommand.Refresh(); MeasureRadiusCommand.Refresh();
    }

    /// <summary>Whether a click in the drawing measures.</summary>
    public bool IsMeasuring => _mode is CadImportTool.MeasurePoints or CadImportTool.MeasureLine or CadImportTool.MeasureRadius;

    /// <summary>The finished measurement and what the next click would measure.</summary>
    internal IReadOnlyList<CadMeasure> Measures => [.. new[] { measured, sought }.OfType<CadMeasure>()];

    /// <summary>The finished measurement the label belongs to, or null while the label stands at the pointer.</summary>
    internal CadMeasure? LabelledMeasure => IsMeasuring && sought?.Length is null && measuredFrom is null ? measured : null;

    private string? MeasureStep => LabelledMeasure is { } shown ? shown.Message : sought?.Length is not null ? null : _mode switch
    {
        CadImportTool.MeasureRadius => Strings.CadImportMeasureArc,
        _ when measuredFrom is null => Strings.CadImportMeasureFirst,
        CadImportTool.MeasureLine => Strings.CadImportMeasureTo,
        _ => Strings.CadImportMeasureSecond,
    };

    private string? MeasuredText => (LabelledMeasure ?? sought) is { Length: { } length } shown ? (shown.IsRadius ? "R " : "") + Exactly(length) : null;

    /// <summary>The pointer has moved to a position of the drawing while a measuring tool is active.</summary>
    /// <param name="at">The position in drawing coordinates.</param>
    /// <param name="reach">The distance in drawing units within which an element is meant.</param>
    internal void SeekMeasure(Point at, double reach)
    {
        if (IsMeasuring && HasDrawing) ShowMeasure(Seek(at, reach), measured);
    }

    /// <summary>A click with a measuring tool. Beside the elements it means nothing.</summary>
    internal void Measure(Point at, double reach)
    {
        if (!IsMeasuring || !HasDrawing) return;
        var found = Seek(at, reach);
        if (found is { Length: not null })
        {
            measuredFrom = null;
            ShowMeasure(null, found);
        }
        else if (_mode == CadImportTool.MeasureRadius)
        {
            string? reason = WithoutRadius(at, reach);
            if (reason is not null || measured is { Message: not null }) ShowMeasure(null, reason is null ? null : new() { Message = reason, At = at });
        }
        else if (measuredFrom is null && found is not null)
        {
            measuredFrom = found.Points[0];
            ShowMeasure(Seek(at, reach), null);
        }
    }

    /// <summary>The pointer has left the drawing: only what was picked stays.</summary>
    internal void EndSeekMeasure() => ShowMeasure(measuredFrom is { } from ? new() { Points = [from], At = from } : null, measured);

    /// <summary>Drops the measurement on display or the point picked for the next one. Returns whether there was any.</summary>
    private bool DropMeasure()
    {
        bool any = measuredFrom is not null || measured is not null;
        measuredFrom = null;
        ShowMeasure(null, null);
        return any;
    }

    private void ShowMeasure(CadMeasure? next, CadMeasure? finished)
    {
        if (next is null && sought is null && ReferenceEquals(finished, measured)) return;
        (sought, measured) = (next, finished);
        Notify(nameof(Measures)); Notify(nameof(SketchStep)); Notify(nameof(SketchMeasure));
    }

    private (CadPreviewCanvas.Geometry Of, RawBlockId Space, CadPreviewCanvas.Stroke[] Strokes)? measurable;

    // An ellipse is there twice, as the exact curve and as the lines it is imported with. The exact one counts.
    private CadPreviewCanvas.Stroke[] Measurable
    {
        get
        {
            if (Geometry is not { } shown || ActiveSpace is not { } space) return [];
            if (measurable is { } known && ReferenceEquals(known.Of, shown) && known.Space == space) return known.Strokes;
            var exact = shown.Strokes.Where(stroke => stroke.Conic is not null).Select(stroke => stroke.Curve).ToHashSet();
            CadPreviewCanvas.Stroke[] strokes = [.. shown.Strokes.Where(stroke => stroke.Space == space && stroke.Points.Length > 1
                && (stroke.Conic is not null || !exact.Contains(stroke.Curve)))];
            measurable = (shown, space, strokes);
            return strokes;
        }
    }

    private CadMeasure? Seek(Point at, double reach)
    {
        if (_mode == CadImportTool.MeasureRadius)
            return CadMeasuring.Nearest(Measurable.Where(stroke => stroke.Conic?.CircleRadius is not null), at, reach) is not { } arc ? null
                : new() { Points = [Centre(arc.Stroke.Conic!), arc.Point], Element = arc.Stroke, Length = arc.Stroke.Conic!.CircleRadius, IsRadius = true, At = arc.Point };
        if (_mode == CadImportTool.MeasureLine && measuredFrom is { } from)
        {
            // A line through the point has no distance from it.
            var lines = Measurable.Where(stroke => stroke.IsStraight && Point.Distance(from, CadMeasuring.Perpendicular(from, stroke).Foot) > reach * 1e-6);
            if (CadMeasuring.Nearest(lines, at, reach) is not { } line) return new() { Points = [from], At = from };
            var (foot, end) = CadMeasuring.Perpendicular(from, line.Stroke);
            return new()
            {
                Points = [from, foot], Element = line.Stroke, Extension = end is { } start ? (start, foot) : null, IsPerpendicular = true,
                Length = Point.Distance(from, foot), At = foot,
            };
        }
        // End points and intersections come first, as when drawing. Everywhere else the point of the element nearest to the pointer counts.
        var taken = Targets()?.Find(at, reach, _ => false);
        var found = taken is { } known ? new Point(known.Point.X, known.Point.Y) : CadMeasuring.Nearest(Measurable, at, reach)?.Point;
        if (found is not { } point) return measuredFrom is { } alone ? new() { Points = [alone], At = alone } : null;
        bool second = measuredFrom is { } first && Point.Distance(first, point) > reach * 1e-6;
        return new()
        {
            Points = second ? [measuredFrom!.Value, point] : [point], Snap = taken?.Kind ?? CadSnapKind.None,
            Length = second ? Point.Distance(measuredFrom!.Value, point) : null, At = point,
        };

        static Point Centre(PlacedConic conic) => new(conic.Center.X, conic.Center.Y);
    }

    // An ordinary straight line needs no explanation.
    private string? WithoutRadius(Point at, double reach) => CadMeasuring.Nearest(Measurable, at, reach)?.Stroke is not { } hit ? null
        : !hit.IsStraight ? Strings.CadImportMeasureNoRadius
        : CadMeasuring.IsPieceOfCurve(hit, Measurable) ? Strings.CadImportMeasureDivided : null;

    // A measurement checks a dimension of the drawing. So it is not rounded like a result, but to a thousandth of a millimetre at most.
    private string Exactly(double length)
    {
        if (!TryScale(out var scale) || !scale.TryMetersPerDrawingUnit(out double factor)) return "—";
        var unit = Options.Profile[QuantityKind.SectionDimension];
        int digits = Math.Clamp((int)Math.Ceiling(-Math.Log10(unit.FromSi(1e-6)) - 1e-9), 0, 9);
        double value = Math.Round(unit.FromSi(length * factor), digits, MidpointRounding.AwayFromZero), least = Math.Pow(10, -digits);
        return (value < least ? "< " + Text(least) : Text(value)) + " " + unit.Symbol;

        string Text(double number) => number.ToString("0." + new string('#', digits), CultureInfo.CurrentCulture);
    }
}
