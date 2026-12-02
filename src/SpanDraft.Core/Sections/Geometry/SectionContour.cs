namespace SpanDraft.Core.Sections.Geometry;

/// <summary>An ordered, simple closed boundary. Neighbouring endpoints must be exactly equal.</summary>
public sealed class SectionContour
{
    private readonly Lazy<GeometryIntegration.ContourMoments> moments128;
    private readonly Lazy<GeometryIntegration.ContourMoments> moments256;

    public SectionContour(IEnumerable<SectionSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var copy = segments.ToArray();
        if (copy.Length == 0)
            throw new ArgumentException("A contour must contain at least one segment.", nameof(segments));
        for (var i = 0; i < copy.Length; i++)
        {
            if (copy[i] is null)
                throw new ArgumentException("A contour cannot contain null segments.", nameof(segments));
        }
        for (var i = 0; i < copy.Length; i++)
        {
            if (copy[i].End != copy[(i + 1) % copy.Length].Start)
                throw new ArgumentException("Contour endpoints must form a connected closed chain.", nameof(segments));
        }
        Segments = Array.AsReadOnly(copy);
        Boundary = GeometryBoundary.Resolve(Segments);
        GeometryTopology.ValidateContour(this);

        // A simple closed chain on the same circle with consistent direction makes exactly one turn.
        if (copy[0] is SectionArc first && copy.All(segment => segment is SectionArc arc && first.ContinuesOnSameCircle(arc)))
            CompleteCircle = first;
        IntegrationSegments = CompleteCircle is null ? JoinSubdividedArcs(Boundary) : Boundary;
        Frame = GeometryFrame.Create([this]);
        moments128 = new(() => GeometryIntegration.Prepare(this, 128));
        moments256 = new(() => GeometryIntegration.Prepare(this, 256));
        ScaledArea = GeometryIntegration.Area(this);
    }

    public IReadOnlyList<SectionSegment> Segments { get; }

    internal GeometryBounds ScaledArea { get; }
    internal GeometryFrame Frame { get; }

    internal GeometryIntegration.ContourMoments Moments(int precision) =>
        precision == 128 ? moments128.Value : moments256.Value;
    internal SectionArc? CompleteCircle { get; }
    internal IReadOnlyList<BoundarySegment> Boundary { get; }
    internal IReadOnlyList<BoundarySegment> IntegrationSegments { get; }

    private static IReadOnlyList<BoundarySegment> JoinSubdividedArcs(IReadOnlyList<BoundarySegment> segments)
    {
        var count = segments.Count;
        if (!Enumerable.Range(0, count).Any(Continues))
            return segments;

        // Start at a break so a run that crosses the stored seam is also joined.
        var start = 0;
        while (Continues((start + count - 1) % count))
            start++;

        var joined = new List<BoundarySegment>(count);
        for (var offset = 0; offset < count; offset++)
        {
            var first = (start + offset) % count;
            var last = first;
            while (Continues(last))
            {
                last = (last + 1) % count;
                offset++;
            }
            if (first == last)
            {
                joined.Add(segments[first]);
                continue;
            }

            joined.Add(new(segments[first].Start, segments[last].End, segments[first].Arc));
        }
        return joined;

        bool Continues(int index) => segments[index].Arc is { } arc &&
            segments[(index + 1) % count].Arc is { } next && arc.ContinuesOnSameCircle(next);
    }

    public SectionContour Reversed() => new(Segments.Reverse().Select(segment => segment.Reversed()));
}