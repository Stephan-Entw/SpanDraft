namespace SpanDraft.Core.Sections.Geometry;

/// <summary>An ordered, simple closed boundary. Neighbouring endpoints must be exactly equal.</summary>
public sealed class SectionContour
{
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
        ScaledArea = GeometryTopology.ValidateContour(this);

        // A simple closed chain on the same circle with consistent direction makes exactly one turn.
        if (copy[0] is SectionArc first && copy.All(segment => segment is SectionArc arc && first.ContinuesOnSameCircle(arc)))
            CompleteCircle = first;
        IntegrationSegments = CompleteCircle is null ? JoinSubdividedArcs(copy) : Segments;
    }

    public IReadOnlyList<SectionSegment> Segments { get; }

    internal (double Value, int FrameExponent) ScaledArea { get; }
    internal SectionArc? CompleteCircle { get; }
    internal IReadOnlyList<SectionSegment> IntegrationSegments { get; }

    private IReadOnlyList<SectionSegment> JoinSubdividedArcs(SectionSegment[] segments)
    {
        var count = segments.Length;
        if (!Enumerable.Range(0, count).Any(Continues))
            return Segments;

        // Start at a break so a run that crosses the stored seam is also joined.
        var start = 0;
        while (Continues((start + count - 1) % count))
            start++;

        var joined = new List<SectionSegment>(count);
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

            var arc = (SectionArc)segments[first];
            try
            {
                joined.Add(new SectionArc(arc.Center, arc.Start, segments[last].End, arc.Direction, arc.Radius));
            }
            catch (ArgumentException)
            {
                // A joined sweep or endpoint pair may be outside the representable arc contract.
                for (var i = first; i != (last + 1) % count; i = (i + 1) % count)
                    joined.Add(segments[i]);
            }
        }
        return joined;

        bool Continues(int index) => segments[index] is SectionArc arc &&
            segments[(index + 1) % count] is SectionArc next && arc.ContinuesOnSameCircle(next);
    }

    public SectionContour Reversed() => new(Segments.Reverse().Select(segment => segment.Reversed()));
}