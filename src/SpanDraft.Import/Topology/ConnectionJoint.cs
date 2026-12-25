using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

/// <summary>
/// The point at which two elements meet when the gap between them is closed. Wherever possible it lies on both, so that they
/// are only lengthened or shortened: a line keeps its direction, an arc its center and radius. Otherwise it lies in the middle
/// of the gap. The geometry alone decides, never the order, the direction or the names of the elements.
/// </summary>
/// <param name="FirstGivesWay">Whether the point lies beside the line or circle of the first element, which then has to change.</param>
internal readonly record struct ConnectionJoint(BoundedVector Point, bool FirstGivesWay, bool SecondGivesWay)
{
    internal bool KeepsShape => !FirstGivesWay && !SecondGivesWay;

    /// <summary>The line or circle on which an element ends.</summary>
    private readonly record struct Support(SpaceVector End, SpaceVector Direction, SpaceVector Center, SpaceVector Normal, double Radius)
    {
        internal bool IsLine => Radius == 0;

        internal static Support Of(PlacedCurve curve, SpaceVector end)
        {
            if (curve is PlacedConic arc)
                return new(end, default, SpaceVector.Of(arc.Center), SpaceVector.Of(arc.Shape.U).Cross(SpaceVector.Of(arc.Shape.V)).Normalized(), arc.CircleRadius!.Value);
            var (start, last) = (SpaceVector.Of(((PlacedLine)curve).StartBounds), SpaceVector.Of(((PlacedLine)curve).EndBounds));
            // The nearer end of the line, since a division further along the side can have supplied it.
            return new(end, (last - start).Normalized(), (start - end).Length <= (last - end).Length ? start : last, default, 0);
        }

        internal SpaceVector Nearest(SpaceVector point) => IsLine ? Center + Direction * (point - Center).Dot(Direction)
            : Center + (point - Center) * (Radius / (point - Center).Length);

        internal double Beside(SpaceVector point) => IsLine ? (point - Center).Cross(Direction).Length : Math.Abs((point - Center).Length - Radius);
    }

    /// <param name="first">The line or arc on which the first element ends at <paramref name="a"/>.</param>
    /// <param name="rounding">Distances up to this one only come from rounded coordinates.</param>
    /// <param name="admissible">Whether an end may move from one place to the other.</param>
    internal static ConnectionJoint Find(BoundedVector a, BoundedVector b, PlacedCurve first, PlacedCurve second, double rounding,
        Func<BoundedVector, BoundedVector, bool> admissible)
    {
        // The same digits for either order of the elements.
        if ((b.X.Value, b.Y.Value, b.Z.Value).CompareTo((a.X.Value, a.Y.Value, a.Z.Value)) < 0)
        {
            var reversed = Find(b, a, second, first, rounding, admissible);
            return new(reversed.Point, reversed.SecondGivesWay, reversed.FirstGivesWay);
        }

        var one = Support.Of(first, SpaceVector.Of(a));
        var two = Support.Of(second, SpaceVector.Of(b));
        var chosen = Middle(one, two);
        double least = OnBoth(chosen) ? Movement(chosen) : double.PositiveInfinity;
        foreach (var meeting in Meetings(one, two, rounding))
            if (Movement(meeting) < least && OnBoth(meeting) && admissible(a, Placed(meeting)) && admissible(b, Placed(meeting)))
                (chosen, least) = (meeting, Movement(meeting));
        return new(Placed(chosen), one.Beside(chosen) > rounding, two.Beside(chosen) > rounding);

        bool OnBoth(SpaceVector point) => one.Beside(point) <= rounding && two.Beside(point) <= rounding;
        double Movement(SpaceVector point) => Math.Max((point - one.End).Length, (point - two.End).Length);

        // An end that lies there already keeps every digit.
        BoundedVector Placed(SpaceVector point) => (point - one.End).Length <= rounding ? a : (point - two.End).Length <= rounding ? b
            : point.InPlaceOf(a, rounding);
    }

    // The middle of the gap. A line can turn a little, but an arc beside its circle would be another arc, so it keeps its circle.
    private static SpaceVector Middle(Support one, Support two)
    {
        var middle = (one.End + two.End) * .5;
        return one.IsLine && two.IsLine ? middle : one.IsLine ? two.Nearest(middle) : two.IsLine ? one.Nearest(middle)
            : (one.Nearest(middle) + two.Nearest(middle)) * .5;
    }

    // Where the two lines or circles touch or cross each other.
    private static IEnumerable<SpaceVector> Meetings(Support one, Support two, double rounding)
    {
        if (one.IsLine && two.IsLine)
        {
            var normal = one.Direction.Cross(two.Direction);
            double square = normal.Dot(normal);
            if (square > 0)
                yield return one.Center + one.Direction * ((two.Center - one.Center).Cross(two.Direction).Dot(normal) / square);
            yield break;
        }
        if (one.IsLine)
            (one, two) = (two, one);

        // Along this direction from its center, a circle runs parallel to the line or to the other circle.
        var across = two.IsLine ? two.Nearest(one.Center) - one.Center : two.Center - one.Center;
        double distance = across.Length;
        if (distance <= rounding)
        {
            if (!two.IsLine)
                yield break; // concentric
            across = two.Direction.Cross(one.Normal);
        }
        across = across.Normalized();
        if (two.IsLine)
            yield return one.Center + across * one.Radius;
        else
            foreach (double side in new[] { one.Radius, -one.Radius })
                foreach (double other in new[] { two.Radius, -two.Radius })
                    yield return (one.Center + across * side + two.Center + across * other) * .5;

        double along = two.IsLine ? distance : (distance + (one.Radius - two.Radius) * (one.Radius + two.Radius) / distance) / 2;
        double half = Math.Sqrt((one.Radius - along) * (one.Radius + along));
        if (!(half > 0))
            yield break;
        foreach (double aside in new[] { half, -half })
        {
            var crossing = one.Center + across * along + across.Cross(one.Normal) * aside;
            if (IsCorner(one, crossing, across) && IsCorner(two, crossing, across))
                yield return Refined(crossing);
        }

        // The roots above lose a few digits. A crossing that exists must not be missed for that, so it is put onto both again.
        SpaceVector Refined(SpaceVector point)
        {
            var (a, b) = (Beside(one), Beside(two));
            double cosine = a.Out.Dot(b.Out), square = 1 - cosine * cosine;
            return square > 0 ? point + a.Out * ((cosine * b.By - a.By) / square) + b.Out * ((cosine * a.By - b.By) / square) : point;

            (SpaceVector Out, double By) Beside(Support side)
            {
                var way = point - side.Center;
                var outward = side.IsLine ? one.Normal.Cross(side.Direction) : way.Normalized();
                return (outward, way.Dot(outward) - side.Radius);
            }
        }
    }

    // Rounded coordinates turn a smooth transition into two crossings at a shallow angle, far beside the place where it touches.
    // Meeting there would add a bend that nobody drew. In a corner that was drawn, the arc ends nearer to the crossing.
    private static bool IsCorner(Support side, SpaceVector crossing, SpaceVector across) => side.IsLine ||
        (side.End - crossing).Length < Math.Min((side.End - side.Center - across * side.Radius).Length, (side.End - side.Center + across * side.Radius).Length);
}
