using Avalonia;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>The ways to close the gap at a place with one click.</summary>
public enum CadGapClosing { Merge, Line, Corner, Arc }

/// <summary>
/// Closing the gap at the current place. Merging adjusts the elements that are there, the other ways add new ones between the two
/// ends. Before the click the drawing shows what it would give, because only the user knows what is missing.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    private sealed record GapShape(PlacedPoint First, PlacedPoint Second, PlacedPoint? Corner, double? Bulge);

    private (CadImportProblem Place, CadSourceTopologyResult Topology, GapShape Shape)? knownGap;
    private CadGapClosing? previewed;
    // Both ends of an arc are set by its place, only the curvature is missing. Afterwards the tool from before is active again.
    private CadImportTool? toolBeforeCurvature;

    /// <summary>Adds the two straight extensions of the adjoining lines up to the point where they meet.</summary>
    public ActionCommand CornerCommand { get; private set; } = null!;
    /// <summary>Adds the arc that continues both sides without a kink, or asks for the curvature if there is none.</summary>
    public ActionCommand CurveCommand { get; private set; } = null!;

    /// <summary>Whether new elements between the two ends of the current place would close it.</summary>
    public bool CanBridge => IsCurrentOpen && CurrentProblem!.CanBridge;
    /// <summary>Whether the adjoining lines meet in a corner. Merging a small gap gives the same corner already.</summary>
    public bool CanAddCorner => !CanCloseGap && Gap?.Corner is not null;
    public string CurveText => Gap is { Bulge: null } ? Strings.CadImportGapArcOpen : Strings.CadImportGapArc;
    public string CurveTip => Gap is { Bulge: null } ? Strings.CadImportGapArcOpenTip : Strings.CadImportGapArcTip;

    /// <summary>What the way below the pointer would add, in drawing coordinates.</summary>
    internal Point[] GapPreview
    {
        get
        {
            if (previewed == CadGapClosing.Merge)
                return CanCloseGap && Repairs[GapsHere().First()].Proposal is var repair ? [Drawn(repair.FirstOriginal), Drawn(repair.Joint), Drawn(repair.SecondOriginal)] : [];
            if (previewed is null || Gap is not { } gap) return [];
            var (first, second) = (ToPoint(gap.First), ToPoint(gap.Second));
            return previewed switch
            {
                CadGapClosing.Line => [first, second],
                CadGapClosing.Corner when gap.Corner is { } corner => [first, ToPoint(corner), second],
                CadGapClosing.Arc when gap.Bulge is { } bulge => CadSketchArc.Points(gap.First, gap.Second, bulge),
                _ => [],
            };

            Point Drawn(PlacedPoint point) => ToPoint(InDrawing(point));
        }
    }

    // The place is marked with rounded coordinates far from the origin. New elements need the points of the drawing.
    private GapShape? Gap
    {
        get
        {
            if (!CanBridge || CurrentProblem is not { } place || CurrentSpace?.Topology is not { } topology) return null;
            if (knownGap is { } known && ReferenceEquals(known.Place, place) && ReferenceEquals(known.Topology, topology)) return known.Shape;
            var ends = place.Ends.Select((end, i) => topology.Nodes.FirstOrDefault(node => node.Endpoints.Contains(end))?.Point ?? place.Points[i]).ToArray();
            var shape = new GapShape(ends[0], ends[1], Targets()?.CornerBetween(place.Ends[0], ends[0], place.Ends[1], ends[1]),
                Targets()?.SmoothBulge(place.Ends[0], ends[0], place.Ends[1], ends[1]));
            knownGap = (place, topology, shape);
            return shape;
        }
    }

    /// <summary>The pointer or the focus is on one of the ways to close the gap, or has left it.</summary>
    internal void PreviewGap(CadGapClosing? way)
    {
        if (previewed == way) return;
        previewed = way;
        Notify(nameof(GapPreview)); Notify(nameof(ProblemDetail));
    }

    // What the note says about a place that can be closed: the way below the pointer, or that there are some.
    private string GapDetail(CadImportProblem place)
    {
        if (toolBeforeCurvature is not null) return Strings.CadImportGapCurvature;
        if (previewed == CadGapClosing.Merge && CanCloseGap) return Strings.CadImportGapMergePreview;
        if (previewed is { } way && Gap is { } gap)
        {
            var (first, second) = (ToPoint(gap.First), ToPoint(gap.Second));
            if (way == CadGapClosing.Line) return Format(Strings.CadImportGapLinePreview, Measured(Point.Distance(first, second)));
            if (way == CadGapClosing.Corner && gap.Corner is { } corner)
                return Format(Strings.CadImportGapCornerPreview, Measured(Point.Distance(first, ToPoint(corner))), Measured(Point.Distance(ToPoint(corner), second)));
            if (way == CadGapClosing.Arc)
                return gap.Bulge is { } bulge ? Format(Strings.CadImportGapArcPreview, Measured(CadSketchArc.Radius(gap.First, gap.Second, bulge))) : Strings.CadImportGapArcOpenPreview;
        }
        return place.Description.Length > 0 ? place.Description : HasGapActions ? Strings.CadImportGapConnect : Strings.CadImportGapMissing;
    }

    private void CreateGapCommands()
    {
        BridgeCommand = new ActionCommand(() => Close(gap => [Line(gap.First, gap.Second)]), () => CanBridge);
        CornerCommand = new ActionCommand(() => Close(gap => gap.Corner is { } corner ? [Line(gap.First, corner), Line(corner, gap.Second)] : []), () => CanAddCorner);
        CurveCommand = new ActionCommand(Curve, () => CanBridge);
    }

    private void Close(Func<GapShape, RawGeometry[]> elements)
    {
        // A second click, while the elements are on their way into the drawing, adds no further ones.
        if (PlacementPending || Gap is not { } gap || elements(gap) is not { Length: > 0 } added) return;
        CancelSketch();
        Add(added);
    }

    private void Curve()
    {
        if (PlacementPending || Gap is not { } gap) return;
        if (gap.Bulge is { } bulge)
        {
            Close(_ => [Arc(gap.First, gap.Second, bulge)]);
            return;
        }
        var before = Tool;
        SetMode(CadImportTool.Arc);
        CancelSketch();
        toolBeforeCurvature = before;
        picked.AddRange([gap.First, gap.Second]);
        NotifySketch();
        Notify(nameof(ProblemDetail));
    }

    /// <summary>The curvature is set, or the user does without it. Returns whether it was asked for.</summary>
    private bool EndCurvature()
    {
        if (toolBeforeCurvature is not { } before) return false;
        CancelSketch();
        SetMode(before);
        Notify(nameof(ProblemDetail));
        return true;
    }
}
