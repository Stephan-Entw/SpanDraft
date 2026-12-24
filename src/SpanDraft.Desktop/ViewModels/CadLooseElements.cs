using System.Collections.Immutable;
using System.Globalization;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// Finds selected elements that end freely and most likely do not belong to a contour, such as centre lines and lines that run
/// on beyond a corner. Each is one place with the whole element, instead of one place for each of its ends. This only decides
/// how the findings of a preparation are presented; the user decides whether the element is deselected.
/// </summary>
internal static class CadLooseElements
{
    // An end this close to another piece, measured by the length of its own piece, looks like a gap in a contour.
    private const double GapShare = 0.1;

    // The elements from a free end up to the next free end or up to a branch.
    private sealed record Piece(ImmutableArray<ImportEntityId> Curves, CadOpenEnd Start, CadOpenEnd? End, CadSourceNode? Branch, double Length);

    // What an end of a piece meets.
    private enum Contact { Nothing, Corner, Element, Gap }

    /// <param name="open">The open ends that are a problem.</param>
    /// <param name="joined">Pairs of ends whose gap closes without a question later. A piece runs across them.</param>
    /// <param name="branches">The branches that remain once the loose elements are gone.</param>
    /// <param name="remaining">The open ends that remain then, each with its nearest end among them.</param>
    internal static ImmutableArray<CadImportProblem> Find(CadContourCandidateResult candidate, IReadOnlyList<CadOpenEnd> open,
        IReadOnlyDictionary<ImportEndpointId, ImportEndpointId> joined, IReadOnlySet<ImportEndpointId> continued,
        CadPreviewCanvas.Geometry? geometry, double tolerance, out ImmutableArray<CadSourceNode> branches, out IReadOnlyList<CadOpenEnd> remaining)
    {
        var nodes = candidate.Nodes.SelectMany(node => node.Endpoints.Select(end => (End: end, Node: node))).ToDictionary(pair => pair.End, pair => pair.Node);
        var curves = nodes.Keys.Select(end => end.Segment).Distinct().ToLookup(CadContourSelection.EntityOf);
        var strokes = (geometry?.Strokes ?? []).GroupBy(stroke => stroke.Curve).ToDictionary(group => group.Key, group => group.First());
        var points = open.ToDictionary(end => end.Endpoint, end => Drawing(end.Point));
        var pieces = Pieces();
        var attached = pieces.Where(piece => piece.Branch is not null).ToLookup(piece => piece.Branch!);
        // Ends whose gap closes by itself are no neighbors any more. Neither are the ends of an element that is loose: without
        // the extension lines, for example, a dimension line touches nothing.
        var nearest = open.ToDictionary(end => end.Endpoint, end => end.Nearest);
        var found = new HashSet<Piece>();
        for (Piece[] more; ; found.UnionWith(more))
        {
            Update();
            more = [.. pieces.Where(piece => !found.Contains(piece) && IsWhole(piece) && (piece.Branch is null ? IsLoose(piece) : IsOverhanging(piece)))];
            if (more.Length == 0) break;
            foreach (var end in more.SelectMany(piece => new[] { piece.Start, piece.End }).OfType<CadOpenEnd>()) points.Remove(end.Endpoint);
        }
        var loose = pieces.Where(found.Contains).ToArray();
        var looseArms = loose.Where(piece => piece.Branch is not null).ToLookup(piece => piece.Branch!);
        branches = [.. candidate.Nodes.Where(node => node.Endpoints.Length > 2 && node.Endpoints.Length - looseArms[node].Count() > 2)];
        remaining = [.. open.Where(end => points.ContainsKey(end.Endpoint)).Select(end => nearest[end.Endpoint] == end.Nearest ? end : end with
        {
            Nearest = nearest[end.Endpoint],
            NearestDistanceMeters = nearest[end.Endpoint] is { } next ? Distance(points[end.Endpoint], points[next]) * candidate.ConfirmedMetersPerDrawingUnit : null,
        })];
        return [.. loose.Select(Describe)];

        PlacedPoint Drawing(PlacedPoint point) => candidate.LocalOrigin?.ToDrawing(point) ?? point;

        // The nearest end stays the nearest one as long as it is there.
        void Update()
        {
            foreach (var (end, point) in points)
                if (nearest[end] is { } known && !points.ContainsKey(known))
                    nearest[end] = points.Count < 2 ? null : points.Where(other => other.Key != end).MinBy(other => Distance(point, other.Value)).Key;
        }

        List<Piece> Pieces()
        {
            var ends = open.ToDictionary(end => end.Endpoint);
            var visited = new HashSet<ImportEndpointId>();
            var found = new List<Piece>();
            foreach (var start in open)
            {
                if (!visited.Add(start.Endpoint)) continue;
                var ids = ImmutableArray.CreateBuilder<ImportEntityId>();
                double length = 0;
                for (var at = start.Endpoint; ;)
                {
                    ids.Add(at.Segment);
                    length += Length(at.Segment);
                    var other = new ImportEndpointId(at.Segment, at.Endpoint == ImportEndpoint.Start ? ImportEndpoint.End : ImportEndpoint.Start);
                    var node = nodes[other];
                    if (node.Endpoints.Length == 2)
                        at = node.Endpoints[0] == other ? node.Endpoints[1] : node.Endpoints[0];
                    else if (node.Endpoints.Length == 1 && joined.TryGetValue(other, out var partner))
                        at = partner;
                    else
                    {
                        visited.Add(other);
                        found.Add(new(ids.ToImmutable(), start, ends.GetValueOrDefault(other), node.Endpoints.Length > 2 ? node : null, length));
                        break;
                    }
                }
            }
            return found;
        }

        double Length(ImportEntityId curve)
        {
            if (!strokes.TryGetValue(curve, out var stroke)) return 0;
            double length = 0;
            for (int i = 1; i < stroke.Points.Length; i++) length += Avalonia.Point.Distance(stroke.Points[i - 1], stroke.Points[i]);
            return length;
        }

        // Only whole entities can be deselected: the last segment of a polyline cannot go without the others.
        bool IsWhole(Piece piece) => piece.Curves.GroupBy(CadContourSelection.EntityOf).All(group => curves[group.Key].Count() == group.Count());

        // A single element that meets nothing, or that meets something without belonging to it: it stops just beside a corner that
        // is complete, or it touches or crosses another element near its end, as extension and dimension lines do. Where both ends
        // meet the same kind, it can be a side of a contour. Several connected elements are rather a contour with a missing part,
        // and so is an arc whose own ends are next to each other.
        bool IsLoose(Piece piece) => piece is { Curves.Length: 1, End: { } end } && (Meets(piece, piece.Start), Meets(piece, end)) is var (first, second) &&
            first != Contact.Gap && second != Contact.Gap && (first != second || first == Contact.Nothing) &&
            !continued.Contains(piece.Start.Endpoint) && !continued.Contains(end.Endpoint) &&
            (nearest[piece.Start.Endpoint] != end.Endpoint || piece.Length <= Distance(piece.Start.Point, end.Point) * (1 + 1e-6));

        // A piece that leaves a contour which goes on without it, if need be across a gap. Where every arm ends freely, nothing
        // tells the contour from the rest.
        bool IsOverhanging(Piece piece) => EndsFreely(piece) && piece.Branch!.Endpoints.Length - attached[piece.Branch].Count(EndsFreely) >= 2;

        bool EndsFreely(Piece piece) => found.Contains(piece) || Meets(piece, piece.Start) is Contact.Nothing or Contact.Element;

        Contact Meets(Piece piece, CadOpenEnd end)
        {
            if (end.Reason is not (CadOpenEndReason.NoPartner or CadOpenEndReason.UnsupportedCurve or CadOpenEndReason.SeveralPartners)) return Contact.Gap;
            if (nearest[end.Endpoint] is { } other && !piece.Curves.Contains(other.Segment))
            {
                double distance = Distance(points[end.Endpoint], points[other]);
                if (distance <= piece.Length * GapShare)
                    return end.Reason != CadOpenEndReason.SeveralPartners && Touch(end.Endpoint, other, distance) ? Contact.Element : Contact.Gap;
            }
            // Several partners lie within the tolerance, but no other open end does. So they can only be a corner that is complete.
            return end.Reason == CadOpenEndReason.SeveralPartners ? Contact.Corner : Contact.Nothing;
        }

        // Whether the elements of two neighboring ends touch or cross between these ends. Then nothing is missing between them.
        bool Touch(ImportEndpointId first, ImportEndpointId second, double distance)
        {
            if (!strokes.TryGetValue(first.Segment, out var a) || !strokes.TryGetValue(second.Segment, out var b)) return false;
            Avalonia.Point from = new(points[first].X, points[first].Y), to = new(points[second].X, points[second].Y);
            // A wide tolerance must not turn the gap itself into a contact.
            double near = Math.Max(Math.Min(tolerance, distance / 100), 1e-9 * Math.Max(Math.Abs(from.X), Math.Abs(from.Y)));
            var (ofFirst, ofSecond) = (Around(a.Points), Around(b.Points));
            return ofSecond.Any(s => ToSegment(from, s.A, s.B) <= near) || ofFirst.Any(s => ToSegment(to, s.A, s.B) <= near) ||
                ofFirst.Any(s => ofSecond.Any(o => CadImportProblems.Crossing(s.A, s.B, o.A, o.B) is { } at && Avalonia.Point.Distance(at, from) <= distance + near));

            (Avalonia.Point A, Avalonia.Point B)[] Around(Avalonia.Point[] line) =>
                [.. line.Skip(1).Select((point, i) => (A: line[i], B: point)).Where(s => ToSegment(from, s.A, s.B) <= distance + near)];
        }

        CadImportProblem Describe(Piece piece)
        {
            CadOpenEnd[] ends = piece.End is { } end ? [piece.Start, end] : [piece.Start];
            var (title, detail) = piece.Branch is null && ends.All(e => e.Reason != CadOpenEndReason.SeveralPartners) ? (Strings.CadImportPlaceLoose, Strings.CadImportLooseDetail)
                : piece.Curves.Length == 1 ? (Strings.CadImportPlaceOverhang, Strings.CadImportOverhangDetail)
                : (Strings.CadImportPlaceOverhangs, string.Format(CultureInfo.CurrentUICulture, Strings.CadImportOverhangsDetail, piece.Curves.Length));
            return new(CadImportProblemKind.Loose, detail, [.. ends.Select(e => Drawing(e.Point))], [.. piece.Curves])
            {
                Title = title, Ends = [.. ends.Select(e => e.Endpoint)],
            };
        }
    }

    private static double ToSegment(Avalonia.Point point, Avalonia.Point from, Avalonia.Point to)
    {
        var d = to - from;
        double square = d.X * d.X + d.Y * d.Y;
        double t = square == 0 ? 0 : Math.Clamp(((point.X - from.X) * d.X + (point.Y - from.Y) * d.Y) / square, 0, 1);
        return Avalonia.Point.Distance(point, from + d * t);
    }

    private static double Distance(PlacedPoint a, PlacedPoint b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
}
