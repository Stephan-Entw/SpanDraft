using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

public enum CadImportProblemKind { OpenConnection, Branch, Contours, Regions, Element }

/// <summary>
/// One place of the drawing that keeps the preparation from finishing, with the marked points and elements in drawing
/// coordinates. <see cref="Gap"/> is the distance of the points in drawing units and only guides the zoom.
/// </summary>
public sealed record CadImportProblem(CadImportProblemKind Kind, string Description, ImmutableArray<PlacedPoint> Points,
    ImmutableHashSet<ImportEntityId> Elements, double? Gap = null);

/// <summary>Turns the findings of a preparation into places the user can be shown, without changing any geometry.</summary>
internal static class CadImportProblems
{
    /// <summary>
    /// The open connections. Two ends that are each other's nearest one form a single gap. Ends without a clear partner
    /// that lie within the tolerance of each other form a single place, too.
    /// </summary>
    internal static ImmutableArray<CadImportProblem> OpenConnections(CadContourCandidateResult candidate, double toleranceMeters,
        IReadOnlySet<ImportEndpointId> continued, Func<double, string> length)
    {
        var ends = candidate.OpenEnds.ToDictionary(end => end.Endpoint);
        var used = new HashSet<ImportEndpointId>();
        var problems = ImmutableArray.CreateBuilder<CadImportProblem>();
        // Every end of an ambiguous place names its nearest neighbor there, so the places follow from these links.
        var close = candidate.OpenEnds.Where(end => end is { Reason: CadOpenEndReason.SeveralPartners, Nearest: not null } && end.NearestDistanceMeters <= toleranceMeters)
            .SelectMany(end => new[] { (From: end.Endpoint, To: end.Nearest!.Value), (From: end.Nearest!.Value, To: end.Endpoint) })
            .ToLookup(link => link.From, link => link.To);
        foreach (var end in candidate.OpenEnds)
        {
            if (!used.Add(end.Endpoint))
                continue;
            var place = new List<CadOpenEnd> { end };
            if (close.Contains(end.Endpoint))
                for (int i = 0; i < place.Count; i++)
                    place.AddRange(close[place[i].Endpoint].Where(used.Add).Select(id => ends[id]));
            else if (end.Nearest is { } nearest && ends[nearest].Nearest == end.Endpoint && used.Add(nearest))
                place.Add(ends[nearest]);
            double gap = place.Count < 2 ? 0 : Distance(place[0].Point, place[1].Point);
            problems.Add(new(CadImportProblemKind.OpenConnection, Describe(place),
                [.. place.Select(p => candidate.LocalOrigin?.ToDrawing(p.Point) ?? p.Point)],
                [.. place.Select(p => p.Endpoint.Segment)], gap > 0 ? gap : null));
        }
        return problems.ToImmutable();

        string Describe(List<CadOpenEnd> place)
        {
            string distance = place[0].NearestDistanceMeters is { } meters ? length(meters) : "—";
            var reasons = place.Select(p => p.Reason).ToHashSet();
            if (reasons.Contains(CadOpenEndReason.SeveralPartners)) return Strings.CadImportOpenSeveral;
            if (reasons.Contains(CadOpenEndReason.DecisionRequired)) return Format(Strings.CadImportOpenLarge, distance);
            if (reasons.Contains(CadOpenEndReason.Excluded)) return Strings.CadImportOpenExcluded;
            if (reasons.Contains(CadOpenEndReason.UnsupportedCurve)) return Strings.CadImportOpenUnsupported;
            if (reasons.Contains(CadOpenEndReason.ElementWouldCollapse)) return Strings.CadImportOpenCollapse;
            if (place.Any(p => continued.Contains(p.Endpoint))) return Strings.CadImportOpenContinued;
            return Format(Strings.CadImportOpenGap, distance, length(toleranceMeters));
        }
    }

    /// <summary>The open ends that an element outside the selection continues within the tolerance.</summary>
    internal static HashSet<ImportEndpointId> ContinuedBySource(CadContourCandidateResult candidate, IReadOnlyList<CadSourceNode> nodes,
        IReadOnlySet<ImportEntityId> selected, double tolerance)
    {
        var ends = candidate.OpenEnds.Select(end => (end.Endpoint, Point: candidate.LocalOrigin?.ToDrawing(end.Point) ?? end.Point))
            .OrderBy(end => end.Point.X).ToArray();
        var xs = ends.Select(end => end.Point.X).ToArray();
        var found = new HashSet<ImportEndpointId>();
        if (ends.Length == 0)
            return found;
        foreach (var node in nodes)
        {
            if (node.Endpoints.All(endpoint => selected.Contains(CadContourSelection.EntityOf(endpoint.Segment))))
                continue;
            int i = Array.BinarySearch(xs, node.Point.X - tolerance);
            for (i = i < 0 ? ~i : i; i > 0 && xs[i - 1] >= node.Point.X - tolerance; i--) { }
            for (; i < ends.Length && xs[i] <= node.Point.X + tolerance; i++)
                if (Distance(ends[i].Point, node.Point) <= tolerance)
                    found.Add(ends[i].Endpoint);
        }
        return found;
    }

    /// <summary>The points where more than two selected ends meet.</summary>
    internal static ImmutableArray<CadImportProblem> Branches(CadContourCandidateResult candidate) =>
        [.. candidate.Nodes.Where(node => node.Endpoints.Length > 2).Select(node => new CadImportProblem(CadImportProblemKind.Branch,
            Strings.CadImportBranchDetail, [candidate.LocalOrigin?.ToDrawing(node.Point) ?? node.Point],
            [.. node.Endpoints.Select(endpoint => endpoint.Segment)]))];

    /// <summary>The selected material regions to choose from, each with its whole outer contour.</summary>
    internal static ImmutableArray<CadImportProblem> Regions(CadSectionImportResult result) =>
        [.. result.Regions.Select(region => new CadImportProblem(CadImportProblemKind.Regions, Strings.CadImportBlockOuter, [],
            [.. result.Candidate!.Chains.First(chain => chain.Steps.Any(step => step.Curve == region.OuterSource))
                .Steps.Where(step => step.Curve is not null).Select(step => step.Curve!.Value)]))];

    /// <summary>Two elements that cross, touch or come too close, marked where their drawn curves are closest.</summary>
    internal static CadImportProblem Contours(CadPreviewCanvas.Geometry? geometry, ImportEntityId first, ImportEntityId second, string description) =>
        new(CadImportProblemKind.Contours, description, Closest(geometry, first, second) is { } point ? [point] : [], [first, second]);

    private static PlacedPoint? Closest(CadPreviewCanvas.Geometry? geometry, ImportEntityId first, ImportEntityId second)
    {
        var a = geometry?.Strokes.FirstOrDefault(stroke => stroke.Curve == first)?.Points;
        var b = geometry?.Strokes.FirstOrDefault(stroke => stroke.Curve == second)?.Points;
        if (a is null || b is null || (long)a.Length * b.Length > 4_000_000)
            return null;
        double best = double.PositiveInfinity;
        Point at = default;
        for (int i = 1; i < a.Length; i++)
        for (int j = 1; j < b.Length; j++)
        {
            if (Crossing(a[i - 1], a[i], b[j - 1], b[j]) is { } crossing)
                return new(crossing.X, crossing.Y, 0);
            Try(a[i - 1], b[j - 1], b[j]);
            Try(a[i], b[j - 1], b[j]);
            Try(b[j - 1], a[i - 1], a[i]);
            Try(b[j], a[i - 1], a[i]);
        }
        return double.IsFinite(best) ? new(at.X, at.Y, 0) : null;

        void Try(Point p, Point from, Point to)
        {
            var d = to - from;
            double square = d.X * d.X + d.Y * d.Y;
            double t = square == 0 ? 0 : Math.Clamp(((p.X - from.X) * d.X + (p.Y - from.Y) * d.Y) / square, 0, 1);
            double x = from.X + d.X * t, y = from.Y + d.Y * t, distance = (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y);
            if (distance < best)
                (best, at) = (distance, new Point((p.X + x) / 2, (p.Y + y) / 2));
        }

        static Point? Crossing(Point a, Point b, Point c, Point d)
        {
            var (r, s, w) = (b - a, d - c, c - a);
            double cross = r.X * s.Y - r.Y * s.X;
            if (cross == 0) return null;
            double t = (w.X * s.Y - w.Y * s.X) / cross, u = (w.X * r.Y - w.Y * r.X) / cross;
            return t is >= 0 and <= 1 && u is >= 0 and <= 1 ? a + r * t : null;
        }
    }

    /// <summary>The ends whose nearest other end lies beyond the tolerance. The preparation joins or reports the others.</summary>
    internal static PlacedPoint[] Beyond(PlacedPoint[] ends, double tolerance)
    {
        var sorted = ends.OrderBy(end => end.X).ToArray();
        return [.. sorted.Where((end, i) => !Near(i, -1) && !Near(i, 1))];

        bool Near(int i, int direction)
        {
            for (int j = i + direction; j >= 0 && j < sorted.Length && Math.Abs(sorted[j].X - sorted[i].X) <= tolerance; j += direction)
                if (Distance(sorted[i], sorted[j]) <= tolerance)
                    return true;
            return false;
        }
    }

    private static double Distance(PlacedPoint a, PlacedPoint b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    private static string Format(string format, params object?[] values) => string.Format(CultureInfo.CurrentUICulture, format, values);
}
