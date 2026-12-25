using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

public enum CadImportProblemKind { OpenConnection, Branch, Loose, Contours, Regions, Element, Plane, Unproved }

/// <summary>
/// One place of the drawing that keeps the preparation from finishing, with the marked points and elements in drawing
/// coordinates. <see cref="Gap"/> is the distance of the points in drawing units and only guides the zoom.
/// </summary>
public sealed record CadImportProblem(CadImportProblemKind Kind, string Description, ImmutableArray<PlacedPoint> Points,
    ImmutableHashSet<ImportEntityId> Elements, double? Gap = null)
{
    /// <summary>What is wrong here, in a few words.</summary>
    public string Title { get; init; } = "";
    /// <summary>The ends that meet at this place. They identify it as long as its elements are there.</summary>
    public ImmutableArray<ImportEndpointId> Ends { get; init; } = [];
    /// <summary>Whether a straight line between the two open ends would close this place.</summary>
    public bool CanBridge { get; init; }
    /// <summary>The place is no mistake in itself: the user has to say how it is meant.</summary>
    public bool NeedsDecision { get; init; }
    /// <summary>A later preparation no longer found this problem. The place stays in the list so that it can be visited again.</summary>
    public bool IsSolved { get; init; }
    /// <summary>Branches, loose elements and open ends are found together, and solving one can turn it into the other at the same point.</summary>
    internal bool IsConnection => Kind is CadImportProblemKind.OpenConnection or CadImportProblemKind.Branch or CadImportProblemKind.Loose;
}

/// <summary>Turns the findings of a preparation into places the user can be shown, without changing any geometry.</summary>
internal static class CadImportProblems
{
    /// <summary>Whether an end stays open only because the user has to say how it is meant.</summary>
    internal static bool NeedsDecision(CadOpenEndReason reason) => reason is CadOpenEndReason.DecisionRequired or CadOpenEndReason.SeveralPartners;

    /// <summary>
    /// The open connections. Two ends that are each other's nearest one form a single gap. Ends without a clear partner
    /// that lie within the tolerance of each other form a single place, too.
    /// </summary>
    /// <param name="beside">The ends of elements that run closely beside each other, so that an end face can be missing there.</param>
    internal static ImmutableArray<CadImportProblem> OpenConnections(CadContourCandidateResult candidate, IReadOnlyList<CadOpenEnd> open,
        double toleranceMeters, IReadOnlySet<ImportEndpointId> continued, IReadOnlySet<ImportEndpointId> beside, Func<double, string> length)
    {
        var ends = open.ToDictionary(end => end.Endpoint);
        var used = new HashSet<ImportEndpointId>();
        var nearest = candidate.OpenEnds.Where(end => end.Nearest is not null).Select(end => (end.Endpoint, end.Nearest!.Value)).ToHashSet();
        var problems = ImmutableArray.CreateBuilder<CadImportProblem>();
        // Every end of an ambiguous place names its nearest neighbor there, so the places follow from these links.
        var close = open.Where(end => end is { Reason: CadOpenEndReason.SeveralPartners, Nearest: not null } && end.NearestDistanceMeters <= toleranceMeters)
            .SelectMany(end => new[] { (From: end.Endpoint, To: end.Nearest!.Value), (From: end.Nearest!.Value, To: end.Endpoint) })
            .ToLookup(link => link.From, link => link.To);
        foreach (var end in open)
        {
            if (!used.Add(end.Endpoint))
                continue;
            var place = new List<CadOpenEnd> { end };
            if (close.Contains(end.Endpoint))
                for (int i = 0; i < place.Count; i++)
                    place.AddRange(close[place[i].Endpoint].Where(id => ends.ContainsKey(id) && used.Add(id)).Select(id => ends[id]));
            else if (end.Nearest is { } other && ends.TryGetValue(other, out var partner) && partner.Nearest == end.Endpoint && used.Add(other))
                place.Add(partner);
            double gap = place.Count < 2 ? 0 : Distance(place[0].Point, place[1].Point);
            var (title, description) = Describe(place);
            problems.Add(new(CadImportProblemKind.OpenConnection, description,
                [.. place.Select(p => candidate.LocalOrigin?.ToDrawing(p.Point) ?? p.Point)],
                [.. place.Select(p => p.Endpoint.Segment)], gap > 0 ? gap : null)
            {
                Title = title, Ends = [.. place.Select(p => p.Endpoint)],
                // Where the drawing already continues or the partner is unclear, the selection is what has to change. An end of a
                // loose element between the two also counts: a line past it would cut off a part of the contour. If a repair of
                // the two ends is known, they belong together, and the line is the other way to close the gap.
                CanBridge = place.Count == 2 && nearest.Contains((place[0].Endpoint, place[1].Endpoint)) && nearest.Contains((place[1].Endpoint, place[0].Endpoint))
                    && place.All(p => p.Reason is CadOpenEndReason.DecisionRequired or CadOpenEndReason.Excluded
                        || p.Reason != CadOpenEndReason.SeveralPartners && !continued.Contains(p.Endpoint)),
                NeedsDecision = place.Any(p => NeedsDecision(p.Reason)),
            });
        }
        return problems.ToImmutable();

        (string Title, string Description) Describe(List<CadOpenEnd> place)
        {
            string distance = place[0].NearestDistanceMeters is { } meters ? length(meters) : "—";
            var reasons = place.Select(p => p.Reason).ToHashSet();
            if (reasons.Contains(CadOpenEndReason.SeveralPartners)) return Open(Strings.CadImportOpenSeveral);
            if (reasons.Contains(CadOpenEndReason.DecisionRequired)) return Gap();
            if (reasons.Contains(CadOpenEndReason.Excluded)) return (Strings.CadImportPlaceGap, Strings.CadImportOpenExcluded);
            if (reasons.Contains(CadOpenEndReason.UnsupportedCurve)) return Open(Strings.CadImportOpenUnsupported);
            if (reasons.Contains(CadOpenEndReason.ElementWouldCollapse)) return Open(Strings.CadImportOpenCollapse);
            if (place.Any(p => continued.Contains(p.Endpoint))) return Open(Strings.CadImportOpenContinued);
            // Within the tolerance the ends are not "too far apart": they wait for the rest of the contour or for a decision.
            if (place.Count > 1 && place[0].NearestDistanceMeters <= toleranceMeters) return Gap();
            return Open(Format(Strings.CadImportOpenGap, distance, length(toleranceMeters)));

            (string, string) Gap() => (Strings.CadImportPlaceGap, Format(place.Any(p => beside.Contains(p.Endpoint)) ? Strings.CadImportOpenBeside : Strings.CadImportOpenLarge, distance));
            static (string, string) Open(string text) => (Strings.CadImportPlaceOpen, text);
        }
    }

    /// <summary>
    /// The list of places after another preparation. A place that is still a problem keeps its position and takes over the
    /// new description, a solved one stays as solved, and new ones follow at the end. A place the preparation did not get to
    /// examine again keeps its state: <paramref name="solved"/> decides that for the places that were not found.
    /// </summary>
    /// <remarks>
    /// The same elements or ends make the same place, whatever is wrong there now. Only a place whose elements have all been
    /// replaced is recognized by its position, and only once every place that is still known by its ends has been found.
    /// </remarks>
    internal static ImmutableArray<CadImportProblem> Continue(ImmutableArray<CadImportProblem> known, ImmutableArray<CadImportProblem> found,
        double tolerance, Func<CadImportProblem, bool> solved)
    {
        var places = known.ToArray();
        var matched = new bool[places.Length];
        var remaining = Enumerable.Range(0, found.Length).ToHashSet();
        var atEnd = remaining.Where(at => found[at].IsConnection).SelectMany(at => found[at].Ends.Select(end => (end, at))).ToLookup(pair => pair.end, pair => pair.at);
        var others = remaining.Where(at => !found[at].IsConnection).ToArray();
        Match(place => SameElements(place).Where(at => found[at].Kind == place.Kind).Select(at => (at, 0d)));
        Match(place => SameElements(place).Select(at => (at, 0d)));
        Match(place => place.IsConnection ? remaining.Where(at => found[at].IsConnection).Select(at => (at, Distance: Closest(place, found[at])))
            .Where(next => next.Distance <= Math.Max(tolerance, place.Points.Select(Rounding).DefaultIfEmpty().Max())) : []);
        for (int i = 0; i < places.Length; i++)
            if (!matched[i] && !places[i].IsSolved && solved(places[i]))
                places[i] = places[i] with { IsSolved = true };
        return [.. places, .. remaining.Order().Select(at => found[at])];

        IEnumerable<int> SameElements(CadImportProblem place) => place.IsConnection ? place.Ends.SelectMany(end => atEnd[end])
            : others.Where(at => found[at].Kind == place.Kind && (place.Kind == CadImportProblemKind.Regions
                ? place.Elements.Overlaps(found[at].Elements) : place.Elements.SetEquals(found[at].Elements)));

        // The smallest distance wins, so that of two neighbors the closer one is taken.
        void Match(Func<CadImportProblem, IEnumerable<(int At, double Distance)>> candidates)
        {
            foreach (var (i, at, _) in Enumerable.Range(0, places.Length).Where(i => !matched[i])
                .SelectMany(i => candidates(places[i]).Select(next => (Place: i, next.At, next.Distance))).OrderBy(pair => pair.Distance).ToArray())
            {
                if (matched[i] || !remaining.Remove(at)) continue;
                (places[i], matched[i]) = (found[at], true);
            }
        }
    }

    private static double Closest(CadImportProblem first, CadImportProblem second) =>
        first.Points.SelectMany(a => second.Points.Select(b => Distance(a, b))).DefaultIfEmpty(double.PositiveInfinity).Min();

    /// <summary>
    /// How far two coordinates of the same point can differ by rounding alone, a few units in the last place. The coordinates of
    /// a section far from the origin are converted back, but nothing makes them less certain than that.
    /// </summary>
    internal static double Rounding(PlacedPoint point)
    {
        double largest = Math.Max(Math.Abs(point.X), Math.Abs(point.Y));
        return 8 * (Math.BitIncrement(largest) - largest);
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
    internal static ImmutableArray<CadImportProblem> Branches(CadContourCandidateResult candidate, ImmutableArray<CadSourceNode> branches) =>
        [.. branches.Select(node => new CadImportProblem(CadImportProblemKind.Branch,
            Strings.CadImportBranchDetail, [candidate.LocalOrigin?.ToDrawing(node.Point) ?? node.Point],
            [.. node.Endpoints.Select(endpoint => endpoint.Segment)]) { Title = Strings.CadImportPlaceBranch, Ends = node.Endpoints })];

    /// <summary>The selected material regions to choose from, each with its whole outer contour.</summary>
    internal static ImmutableArray<CadImportProblem> Regions(CadSectionImportResult result) =>
        [.. result.Regions.Select(region => new CadImportProblem(CadImportProblemKind.Regions, Strings.CadImportBlockRegions, [],
            [.. result.Candidate!.Chains.First(chain => chain.Steps.Any(step => step.Curve == region.OuterSource))
                .Steps.Where(step => step.Curve is not null).Select(step => step.Curve!.Value)]) { Title = Strings.CadImportPlaceRegion })];

    /// <summary>Two elements that cross, touch or come too close, marked where their drawn curves are closest.</summary>
    internal static CadImportProblem Contours(CadPreviewCanvas.Geometry? geometry, ImportEntityId first, ImportEntityId second,
        string title, string description) =>
        new(CadImportProblemKind.Contours, description, Closest(geometry, first, second) is { } point ? [point] : [], [first, second]) { Title = title };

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
    }

    /// <summary>The point where two segments cross, or null.</summary>
    internal static Point? Crossing(Point a, Point b, Point c, Point d)
    {
        var (r, s, w) = (b - a, d - c, c - a);
        double cross = r.X * s.Y - r.Y * s.X;
        if (cross == 0) return null;
        double t = (w.X * s.Y - w.Y * s.X) / cross, u = (w.X * r.Y - w.Y * r.X) / cross;
        return t is >= 0 and <= 1 && u is >= 0 and <= 1 ? a + r * t : null;
    }

    private static double Distance(PlacedPoint a, PlacedPoint b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    private static string Format(string format, params object?[] values) => string.Format(CultureInfo.CurrentUICulture, format, values);
}
