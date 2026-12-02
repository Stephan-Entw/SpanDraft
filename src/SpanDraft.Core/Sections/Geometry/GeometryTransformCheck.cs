namespace SpanDraft.Core.Sections.Geometry;

internal sealed class GeometryRotation
{
    private readonly GeometryBounds cosine;
    private readonly GeometryBounds sine;
    private readonly GeometryBounds length;

    internal GeometryRotation(GeometryBounds cosine, GeometryBounds sine)
    {
        this.cosine = cosine with { Precision = 256 };
        this.sine = sine with { Precision = 256 };
        length = (this.cosine.Square() + this.sine.Square()).Sqrt();
    }

    internal static GeometryRotation ToVertical(GeometryVector edge)
    {
        var zSign = GeometryBoundary.Sign(edge.Z);
        return zSign < 0 ? new(-edge.Z, -edge.Y) : new(edge.Z, edge.Y);
    }

    internal GeometryVector Apply(GeometryVector vector)
    {
        var y = vector.Y with { Precision = 256 };
        var z = vector.Z with { Precision = 256 };
        return new((cosine * y - sine * z) / length, (sine * y + cosine * z) / length);
    }

    internal (double Y, double Z) Map(double y, double z)
    {
        var point = Apply(new(GeometryBounds.Exact(y, 256), GeometryBounds.Exact(z, 256)));
        return (point.Y.Approximation, point.Z.Approximation);
    }
}

internal static class GeometryTransformCheck
{
    private const int Precision = 256;

    internal static GeometryBounds Boundary(SectionContour before, SectionContour after, GeometryRotation rotation, int alignedEdge)
    {
        var displacement = GeometryBounds.Exact(0, Precision);
        Preserve(before.ScaledArea, after.ScaledArea, "enclosed area");
        for (var i = 0; i < before.Boundary.Count; i++)
        {
            var a = before.Boundary[i];
            var b = after.Boundary[i];
            var startA = a.Start.Evaluate(Precision);
            var endA = a.End.Evaluate(Precision);
            var startB = b.Start.Evaluate(Precision);
            var endB = b.End.Evaluate(Precision);
            var shift = (rotation.Apply(startA) - startB).Squared.Sqrt();
            if (a.Arc is not { } arc)
            {
                var oldEdge = endA - startA;
                var newEdge = endB - startB;
                var length = oldEdge.Squared.Sqrt();
                Preserve(length, newEdge.Squared.Sqrt(), "edge length");
                Within(shift, length.ScaleB(-44), "edge endpoint");
                Within((rotation.Apply(oldEdge) - newEdge).Squared.Sqrt(), length.ScaleB(-44), "edge direction");
                displacement = GeometryBounds.Max(displacement, GeometryBounds.Max(shift,
                    (rotation.Apply(endA) - endB).Squared.Sqrt()));
                if (alignedEdge == i)
                    Within(newEdge.Y.Abs(), length.ScaleB(-44), "vertical edge alignment");
                continue;
            }

            var transformedArc = b.Arc!;
            var radius = GeometryBounds.Exact(arc.Radius.Meters, Precision);
            var centerA = GeometryVector.Point(arc.Center, Precision);
            var centerB = GeometryVector.Point(transformedArc.Center, Precision);
            var centerShift = (rotation.Apply(centerA) - centerB).Squared.Sqrt();
            Within(centerShift, radius.ScaleB(-44), "circle center");
            if (a.FullCircle)
            {
                displacement = GeometryBounds.Max(displacement, centerShift);
                continue;
            }
            Within(shift, radius.ScaleB(-44), "arc endpoint");
            var originalAngle = SignedHalfAngle(a);
            var transformedAngle = SignedHalfAngle(b);
            var difference = originalAngle.Sign == transformedAngle.Sign
                ? (originalAngle - transformedAngle).Abs()
                : GeometryAngles.Pi(Precision) - originalAngle.Abs() - transformedAngle.Abs();
            var seven = GeometryBounds.Exact(7, Precision);
            Within(difference, originalAngle.Abs().ScaleB(-46) / seven, "analytic arc sweep");
            // Compare points at equal fractions of the sweep. The difference
            // of two unit directions is bounded by the angle between them.
            displacement = GeometryBounds.Max(displacement,
                shift + centerShift.ScaleB(1) + radius * difference.ScaleB(1));
        }
        return displacement;
    }

    internal static void Properties(SectionContour afterOuter, GeometryMeasure before,
        GeometryMeasure after, GeometryRotation rotation, GeometryBounds displacement)
    {
        Preserve(before.Area.ScaleB(2 * before.Exponent), after.Area.ScaleB(2 * after.Exponent), "net area");
        var power = 4 * (before.Exponent - after.Exponent);
        var i1 = before.I1.ScaleB(power);
        var i2 = before.I2.ScaleB(power);
        Preserve(i1, after.I1, "first principal moment");
        Preserve(i2, after.I2, "second principal moment");
        var one = GeometryBounds.Exact(1, Precision);
        var zero = GeometryBounds.Exact(0, Precision);
        var (c, s) = rotation.Apply(new(one, zero));
        var iy = before.Iy.ScaleB(power);
        var iz = before.Iz.ScaleB(power);
        var product = before.Iyz.ScaleB(power);
        var rotated = c * s * product.ScaleB(1);
        var tensorBudget = i1.ScaleB(-44);
        Within((c.Square() * iy + s.Square() * iz + rotated - after.Iy).Abs(), tensorBudget, "I_y");
        Within((s.Square() * iy + c.Square() * iz - rotated - after.Iz).Abs(), tensorBudget, "I_z");
        Within((c * s * (iz - iy) + (c.Square() - s.Square()) * product - after.Iyz).Abs(), tensorBudget, "I_yz");
        var centroidShift = (rotation.Apply(before.WorldCentroid) - after.WorldCentroid).Squared.Sqrt();
        Within(centroidShift, before.Span.ScaleB(before.Exponent - 44), "centroid");

        // Support changes by at most the maximum point and centroid shifts.
        // Project explicitly only when this bound leaves the comparison open.
        Support(before.FirstAxis.Perpendicular, before.C1Positive, before.C1Negative);
        Support(before.FirstAxis, before.C2Positive, before.C2Negative);

        void Support(GeometryVector original, GeometryBounds positive, GeometryBounds negative)
        {
            var direction = rotation.Apply(original);
            var beforeMoment = MomentAbout(before, original.Perpendicular).ScaleB(power);
            var afterMoment = MomentAbout(after, direction.Perpendicular);
            var scale = before.Exponent - after.Exponent;
            positive = positive.ScaleB(scale);
            negative = negative.ScaleB(scale);
            var extra = (displacement + centroidShift).ScaleB(-after.Exponent).Upper;
            var plus = (positive with { Precision = Precision }).WithError(extra);
            var minus = (negative with { Precision = Precision }).WithError(extra);
            if (Covered(positive, plus) && Covered(negative, minus))
                return;
            (plus, minus) = GeometryProjection.Extrema(afterOuter, after.Frame,
                new(after.Centroid.Y with { Precision = Precision }, after.Centroid.Z with { Precision = Precision }), direction);
            Preserve(positive, plus, "positive extreme-fiber distance");
            Preserve(negative, minus, "negative extreme-fiber distance");
            Preserve(beforeMoment / positive, afterMoment / plus, "positive section modulus");
            Preserve(beforeMoment / negative, afterMoment / minus, "negative section modulus");

            bool Covered(GeometryBounds originalDistance, GeometryBounds shifted) => shifted.Lower.Sign > 0 &&
                Preserved(originalDistance, shifted) && Preserved(beforeMoment / originalDistance, afterMoment / shifted);
        }
    }

    // The validation direction is fixed by the requested rotation. When
    // rounding changes the eigenvectors, its inertia is a tensor projection.
    internal static GeometryBounds MomentAbout(GeometryMeasure measure, GeometryVector axis) =>
        axis.Y.Square() * measure.Iy + axis.Z.Square() * measure.Iz -
        (axis.Y * axis.Z * measure.Iyz).ScaleB(1);

    private static GeometryBounds SignedHalfAngle(BoundarySegment segment)
    {
        var arc = segment.Arc!;
        var start = segment.Start.DirectionFrom(arc, Precision);
        var end = segment.End.DirectionFrom(arc, Precision);
        var cross = start.Cross(end);
        var angle = GeometryAngles.HalfAngle(cross, start.Dot(end));
        var sign = cross.Sign ?? throw new ArgumentException("The transformed arc sweep cannot be resolved.");
        return sign * (arc.Direction == ArcDirection.Counterclockwise ? 1 : -1) < 0 ? -angle : angle;
    }

    private static void Preserve(GeometryBounds before, GeometryBounds after, string quantity)
    {
        if (!Preserved(before, after))
            throw new ArgumentException($"The transformed section must preserve the {quantity} within the numerical budget.");
    }

    private static bool Preserved(GeometryBounds before, GeometryBounds after) =>
        ((before with { Precision = Precision }) - after).Abs().Upper.CompareTo(before.Abs().ScaleB(-44).Lower) <= 0;

    private static void Within(GeometryBounds difference, GeometryBounds budget, string quantity)
    {
        if (difference.Upper.CompareTo(budget.Lower) > 0)
            throw new ArgumentException($"The transformed section must preserve the {quantity} within the numerical budget.");
    }
}
