using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class SectionImportRun
{
    private readonly Dictionary<ImportEntityId, CadMeterArc> quarterOutput = [];
    private readonly Dictionary<ImportEndpointId, (ImportEndpointId Partner, CadMeterPoint Output,
        DyadicVector Source, BoundedVector Error)> quarterJoints = [];
    private readonly Dictionary<ImportEndpointId, DyadicVector> quarterSourcePoints = [];
    private readonly Dictionary<ImportEntityId, (DyadicVector Center, Dyadic Radius, DyadicVector U, DyadicVector V)>
        quarterSourceArcs = [];
    private int quarterGridExponent;

    private void PrepareQuarterOutput()
    {
        if (candidate.QuarterArcRepairs.IsEmpty)
            return;

        // The qualified repair is an XY line-and-quarter ring. It cannot change a different
        // support family or the relationship of multiple material boundaries.
        if (candidate.Chains.Length != 1 || candidate.GapEdges.Length != 0 ||
            analytic.Count != candidate.Chains[0].Steps.Length ||
            candidate.QuarterArcRepairs.Length != analytic.Values.Count(c => c is PlacedConic) ||
            frame.Basis.X != new BoundedVector(1, 0, 0) || frame.Basis.Y != new BoundedVector(0, 1, 0))
            throw new Refusal(CadSectionImportIssue.BoundaryRelationshipUnproved);

        double extent = 0;
        foreach (var node in candidate.Nodes)
        {
            Check();
            var position = frame.Position(Exact(node.Point)) * scale;
            extent = Math.Max(extent, Math.Max(Up(position.X), Up(position.Y)));
        }
        foreach (var edit in candidate.QuarterArcRepairs)
        {
            Check();
            var arc = (PlacedConic)analytic[edit.Decision.Arc];
            var local = frame.Position(arc.Shape.Center) * scale;
            extent = Math.Max(extent, Bounded.Add(Math.Max(Up(local.X), Up(local.Y)),
                Up((Bounded)arc.CircleRadius!.Value * scale)));
        }
        if (extent <= 0 || !double.IsFinite(extent))
            throw new Refusal(CadSectionImportIssue.InsufficientPrecision);
        // Every coordinate and radius lies on this power-of-two grid. Guard bits make
        // center +/- radius exact in the output, including after the final SI conversion.
        quarterGridExponent = Math.Max(-1074, Math.ILogB(extent) - 48);

        foreach (var repair in candidate.QuarterArcRepairs)
        {
            Check();
            Charge(896);
            var edit = repair.Decision;
            CheckRepairBound(repair.DisplacementBoundDrawingUnits, edit.Arc);
            var conic = (PlacedConic)analytic[edit.Arc];
            var shape = conic.Shape;
            var localCenter = frame.Position(shape.Center) * scale;
            var outputCenter = new CadMeterPoint(Grid(localCenter.X.Value), Grid(localCenter.Y.Value));
            var rawRadius = (Bounded)conic.CircleRadius!.Value * scale;
            double radius = Grid(rawRadius.Value);
            if (!(radius > 0) || !double.IsFinite(radius))
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, edit.Arc);
            var centerError = Meter(outputCenter) - localCenter;
            conversionBound = Math.Max(conversionBound, Bounded.Add(Up(centerError.X),
                Bounded.Add(Up(centerError.Y), Up(rawRadius - radius))));
            quarterOutput.Add(edit.Arc, new(outputCenter, radius, true, false));
            quarterSourceArcs.Add(edit.Arc, (DyadicVector.Values(shape.Center), conic.CircleRadius.Value,
                DyadicVector.Values(CandidateRun.QuarterRadial(shape, edit.StartQuadrant)),
                DyadicVector.Values(CandidateRun.QuarterRadial(shape, edit.StartQuadrant + 1))));
            Add(ImportEndpoint.Start, edit.StartLine, edit.StartQuadrant);
            Add(ImportEndpoint.End, edit.EndLine, edit.StartQuadrant + 1);

            void Add(ImportEndpoint endpoint, ImportEndpointId lineEnd, int quadrant)
            {
                var radial = CandidateRun.QuarterRadial(shape, quadrant);
                var desired = localCenter + radial * scale;
                var direction = (quadrant & 3) switch
                {
                    0 => new BoundedVector(radius, 0, 0),
                    1 => new(0, radius, 0),
                    2 => new(-radius, 0, 0),
                    _ => new(0, -radius, 0),
                };
                var actual = Meter(outputCenter) + direction;
                if (!actual.IsFinite || !Exact2(actual))
                    throw new Refusal(CadSectionImportIssue.InsufficientPrecision, edit.Arc);
                var error = actual - desired;
                var original = DyadicVector.Values(shape.Center) + DyadicVector.Values(radial);
                var arcEnd = new ImportEndpointId(edit.Arc, endpoint);
                quarterJoints.Add(arcEnd, (lineEnd, Point(actual), original, error));
                quarterJoints.Add(lineEnd, (arcEnd, Point(actual), original, error));
                moved.Add(arcEnd);
                moved.Add(lineEnd);
            }
        }

        VerifyQuarterSourceRing();
    }

    private (CadMeterPoint Point, double Error) QuarterOutputPoint(CadSourceNode node)
    {
        if (quarterOutput.Count == 0)
            return Project(Exact(node.Point));
        if (quarterJoints.TryGetValue(node.Endpoints[0], out var joint))
        {
            if (node.Endpoints.Length != 2 || node.Endpoints[1] != joint.Partner)
                throw new Refusal(CadSectionImportIssue.InvalidBoundary, node.Endpoints[0].Segment);
            return (joint.Output, Bounded.Add(Up(joint.Error.X), Up(joint.Error.Y)));
        }
        var (p, error) = Project(Exact(node.Point));
        var rounded = new CadMeterPoint(Grid(p.X), Grid(p.Y));
        return (rounded, Bounded.Add(error, Bounded.Add(Up((Bounded)p.X - rounded.X), Up((Bounded)p.Y - rounded.Y))));
    }

    private double Grid(double metres) =>
        Math.ScaleB(Math.Round(Math.ScaleB(metres, -quarterGridExponent)), quarterGridExponent);

    private void VerifyQuarterSourceRing()
    {
        foreach (var node in candidate.Nodes)
        foreach (var id in node.Endpoints)
        {
            Check();
            Charge(160);
            if (quarterJoints.TryGetValue(id, out var repaired))
            {
                quarterSourcePoints.Add(id, repaired.Source);
                continue;
            }
            if (analytic[id.Segment] is not PlacedLine line)
                throw new Refusal(CadSectionImportIssue.BoundaryRelationshipUnproved, id.Segment);
            var original = id.Endpoint == ImportEndpoint.Start ? line.StartBounds : line.EndBounds;
            if (!Exact2(original) || original.Z.Error != 0 || !moved.Contains(id) && original.Point != node.Point)
                throw new Refusal(CadSectionImportIssue.BoundaryRelationshipUnproved, id.Segment);
            quarterSourcePoints.Add(id, DyadicVector.Values(Exact(node.Point)));
        }
        foreach (var node in candidate.Nodes)
        {
            Check();
            if (node.Endpoints.Length != 2 || quarterSourcePoints[node.Endpoints[0]] != quarterSourcePoints[node.Endpoints[1]])
                throw new Refusal(CadSectionImportIssue.InvalidBoundary, node.Endpoints[0].Segment);
            var first = node.Endpoints[0];
            var second = node.Endpoints[1];
            if (analytic[first.Segment] is not PlacedLine || analytic[second.Segment] is not PlacedLine)
                continue;
            var a = Outgoing(first);
            var b = Outgoing(second);
            if (a.Cross(b).Magnitude.Sign == 0 && a.Dot(b).Sign >= 0)
                throw new Refusal(CadSectionImportIssue.InvalidBoundary, first.Segment);
        }
        foreach (var edit in candidate.QuarterArcRepairs.Select(r => r.Decision))
        {
            Check();
            var arc = (PlacedConic)analytic[edit.Arc];
            var u = DyadicVector.Values(CandidateRun.QuarterRadial(arc.Shape, edit.StartQuadrant));
            var v = DyadicVector.Values(CandidateRun.QuarterRadial(arc.Shape, edit.StartQuadrant + 1));
            if (HasAdditionalRoot(edit.StartLine, u, v) || HasAdditionalRoot(edit.EndLine, v, u))
                throw new Refusal(CadSectionImportIssue.InvalidBoundary, edit.Arc);

            bool HasAdditionalRoot(ImportEndpointId line, DyadicVector radial, DyadicVector otherRadial)
            {
                var other = new ImportEndpointId(line.Segment,
                    line.Endpoint == ImportEndpoint.Start ? ImportEndpoint.End : ImportEndpoint.Start);
                var direction = quarterSourcePoints[other] - quarterSourcePoints[line];
                var length = direction.Dot(direction);
                if (length.Sign <= 0)
                    return true;
                var numerator = -radial.Dot(direction) * 2;
                if (numerator.Sign <= 0 || numerator.Exceeds(length))
                    return false;
                // The exact second root is numerator/length. Compare its scaled radial
                // vector with both quarter axes, without computing a rounded parameter.
                var hit = new DyadicVector(radial.X * length + direction.X * numerator,
                    radial.Y * length + direction.Y * numerator, radial.Z * length + direction.Z * numerator);
                return hit.Dot(radial).Sign >= 0 && hit.Dot(otherRadial).Sign >= 0;
            }
        }

        DyadicVector Outgoing(ImportEndpointId id)
        {
            var other = id.Endpoint == ImportEndpoint.Start ? ImportEndpoint.End : ImportEndpoint.Start;
            return quarterSourcePoints[new(id.Segment, other)] - quarterSourcePoints[id];
        }
    }

    private bool QuarterSourceDisjoint(ImportEntityId first, ImportEntityId second)
    {
        var (a, b) = Ends(first);
        var (c, d) = Ends(second);
        if (AxisSeparated(a.X, b.X, c.X, d.X) || AxisSeparated(a.Y, b.Y, c.Y, d.Y))
            return true;
        bool firstArc = quarterSourceArcs.TryGetValue(first, out var one);
        bool secondArc = quarterSourceArcs.TryGetValue(second, out var two);
        if (firstArc && secondArc)
        {
            var delta = one.Center - two.Center;
            var distance = delta.Dot(delta);
            var sum = one.Radius + two.Radius;
            var difference = one.Radius - two.Radius;
            return distance.Exceeds(sum * sum) || (difference * difference).Exceeds(distance);
        }
        if (firstArc)
            return LineMissesQuarter(c - one.Center, d - one.Center, one.U, one.V, one.Radius);
        if (secondArc)
            return LineMissesQuarter(a - two.Center, b - two.Center, two.U, two.V, two.Radius);
        return (b - a).Cross(c - a).Z.Sign * (b - a).Cross(d - a).Z.Sign > 0 ||
            (d - c).Cross(a - c).Z.Sign * (d - c).Cross(b - c).Z.Sign > 0;

        (DyadicVector, DyadicVector) Ends(ImportEntityId id) =>
            (quarterSourcePoints[new(id, ImportEndpoint.Start)], quarterSourcePoints[new(id, ImportEndpoint.End)]);

        static bool AxisSeparated(Dyadic a, Dyadic b, Dyadic c, Dyadic d) =>
            Less(Max(a, b), Min(c, d)) || Less(Max(c, d), Min(a, b));
        static Dyadic Min(Dyadic a, Dyadic b) => Less(a, b) ? a : b;
        static Dyadic Max(Dyadic a, Dyadic b) => Less(a, b) ? b : a;
        static bool Less(Dyadic a, Dyadic b) => (a - b).Sign < 0;
    }

    private readonly record struct Ratio(Dyadic Numerator, Dyadic Denominator)
    {
        internal bool Before(Ratio other) => (Numerator * other.Denominator - other.Numerator * Denominator).Sign < 0;
    }

    private static bool LineMissesQuarter(DyadicVector a, DyadicVector b, DyadicVector u, DyadicVector v, Dyadic radius)
    {
        var low = new Ratio(0, 1);
        var high = new Ratio(1, 1);
        if (!Clip(a.Dot(u), b.Dot(u)) || !Clip(a.Dot(v), b.Dot(v)))
            return true;
        var direction = b - a;
        var length = direction.Dot(direction);
        if (length.Sign <= 0)
            return false;
        var nearest = new Ratio(-a.Dot(direction), length);
        if (nearest.Before(low))
            nearest = low;
        else if (high.Before(nearest))
            nearest = high;
        return RadialSign(nearest) > 0 || RadialSign(low) < 0 && RadialSign(high) < 0;

        bool Clip(Dyadic start, Dyadic end)
        {
            if (start.Sign >= 0 && end.Sign >= 0)
                return true;
            if (start.Sign < 0 && end.Sign < 0)
                return false;
            if (start.Sign < 0)
            {
                var crossing = new Ratio(-start, end - start);
                if (low.Before(crossing))
                    low = crossing;
            }
            else
            {
                var crossing = new Ratio(start, start - end);
                if (crossing.Before(high))
                    high = crossing;
            }
            return !high.Before(low);
        }

        int RadialSign(Ratio parameter)
        {
            var x = a.X * parameter.Denominator + direction.X * parameter.Numerator;
            var y = a.Y * parameter.Denominator + direction.Y * parameter.Numerator;
            var r = radius * parameter.Denominator;
            return (x * x + y * y - r * r).Sign;
        }
    }
}
