using System.Collections.Immutable;
using System.Diagnostics;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Import;
using SpanDraft.Import.Placement;
using SpanDraft.Import.Topology;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed class CadSectionImportTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly RawVector Up = new(0, 0, 1);

    [Fact]
    public void RectangleHandsOffCanonicalJointsAndIndependentMechanicalValues()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 4, 2);
        var session = Session(doc);
        var decisions = Decisions(doc, .5);
        var counts = new Dictionary<PlacedPoint, int>();
        var result = SectionImportRun.Run(session, decisions, 256L << 20, Token,
            node => counts[node.Point] = counts.GetValueOrDefault(node.Point) + 1);
        var snapshot = Verified(result);
        Assert.Equal(4, counts.Count);
        Assert.All(counts.Values, count => Assert.Equal(1, count));
        Assert.Equal(4, snapshot.Points.Length);
        for (int i = 0; i < 4; i++)
            Assert.Equal(snapshot.Outer.Segments[i].End, snapshot.Outer.Segments[(i + 1) % 4].Start);
        var section = Handoff(snapshot);
        var props = section.GeometryProperties;
        Near(2, props.Area.SquareMeters);
        Near(.5, props.Centroid.Z.Meters);
        Near(1, props.Centroid.Y.Meters);
        Near(1d / 6, props.Iy.MetersToTheFourth);
        Near(2d / 3, props.Iz.MetersToTheFourth);
        Near(0, props.Iyz.MetersToTheFourth);
        Assert.Contains(section.Axes, a => a.AxisDesignation == SectionAxisDesignation.Y);
        Near(1d / 3, section.GetAxis(SectionAxisDesignation.Y).PositiveSectionModulus.CubicMeters);
        var again = Verified(CadSectionImport.Derive(session, decisions, Token));
        Assert.Equal(snapshot.Points.ToArray(), again.Points.ToArray());
        Assert.Equal(snapshot.Outer.Segments.ToArray(), again.Outer.Segments.ToArray());
        Assert.Equal(snapshot.Summary, again.Summary);
    }

    [Fact]
    public void RectangleWithDisjointCircularHolesUsesAnalyticAreaAndCentroid()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 8, 6);
        doc.Add(doc.Model, new RawCircle(new(2, 3, 0), 1, Up, 0));
        doc.Add(doc.Model, new RawCircle(new(6, 3, 0), 1, Up, 0));
        var snapshot = Import(doc);
        Assert.Equal(2, snapshot.Holes.Length);
        Assert.All(snapshot.Holes, h => Assert.True(Assert.Single(h.Segments).Arc!.Value.FullTurn));
        var properties = Handoff(snapshot).GeometryProperties;
        Near(48 - 2 * Math.PI, properties.Area.SquareMeters);
        Near(4, properties.Centroid.Y.Meters);
        Near(3, properties.Centroid.Z.Meters);
        Near(144 - Math.PI / 2, properties.Iy.MetersToTheFourth);
        Near(256 - Math.PI / 2 - 8 * Math.PI, properties.Iz.MetersToTheFourth);
    }

    [Fact]
    public void SelectivePolygonalFallbackKeepsValidOpenArcUnchanged()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawPolyline(RawPolylineKind.Lightweight, RawFrame.Object, 1,
            RawField<double>.Stored(0), RawField<RawVector>.Stored(Up), default, default, default, default, default,
            [Vertex(-1, 0) with { Bulge = RawField<double>.Stored(1) }, Vertex(1, 0), Vertex(0, 1)], [], null));
        var session = Session(doc);
        var choices = Decisions(doc);
        var baseline = Verified(CadSectionImport.Derive(session, choices, Token));
        var result = Verified(CadSectionImport.Derive(session, choices with { ExperimentalSelectiveArcApproximation = true }, Token));
        Assert.Single(result.Outer.Segments, segment => segment.Arc is not null);
        Assert.Equal(baseline.Outer.Segments.ToArray(), result.Outer.Segments.ToArray());
        Assert.Equal(baseline.Points.ToArray(), result.Points.ToArray());
        Assert.Equal(baseline.Summary, result.Summary);
    }

    [Theory]
    [InlineData(.5, true, false)]
    [InlineData(.75, false, false)]
    [InlineData(.875, false, false)]
    [InlineData(.5, true, true)]
    [InlineData(.75, false, true)]
    [InlineData(.875, false, true)]
    public void RadialTopologyProofAcceptsInnerEllipseButRejectsContactAndCrossing(double offset, bool accepted, bool automatic)
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawCircle(default, 1, Up, 0));
        doc.Add(doc.Model, new RawEllipse(new(offset, 0, 0), new(.25, 0, 0), .5, 0, Math.Tau, Up, default));
        var product = automatic
            ? SpanDraft.Engineering.CadSectionMeasurement.ImportAutomatic(Session(doc), Decisions(doc), new(1e-7, 1e-7), cancellationToken: Token)
            : SpanDraft.Engineering.CadSectionMeasurement.Import(Session(doc), Decisions(doc), Token);
        if (!accepted)
        {
            Assert.Null(product.Section);
            Assert.Equal(CadSectionImportStatus.Blocked, product.Status);
            return;
        }

        Assert.NotNull(product.Section);
        var snapshot = Verified(product.Geometry);
        Assert.True(Assert.Single(snapshot.Outer.Segments).Arc!.Value.FullTurn);
        Assert.All(Assert.Single(snapshot.Holes).Segments, segment => Assert.Null(segment.Arc));
    }

    [Fact]
    public void RadialTopologyProofEnclosesControlsStoredEndpointsAndCircleError()
    {
        var arc = new CadMeterArc(default, 1, true, true);
        BoundedVector first = new(.25, 0, 0), last = new(.75, 0, 0);
        CadMeterPoint storedFirst = new(.25, 0), storedLast = new(.75, 0);
        Assert.True(SectionImportRun.StrictlyInsideCircle(arc, .1, [first, last], first, last, storedFirst, storedLast));
        Assert.False(SectionImportRun.StrictlyInsideCircle(arc, .25, [first, last], first, last, storedFirst, storedLast));
        Assert.False(SectionImportRun.StrictlyInsideCircle(arc, 0, [first, new(new Bounded(.9, .1), 0, 0)],
            first, last, storedFirst, storedLast));
        Assert.False(SectionImportRun.StrictlyInsideCircle(arc, 0, [first, last], first, last, storedFirst, new(1, 0)));
    }

    [Fact]
    public void SelectivePolygonalFallbackKeepsAnAnalyticallyValidCircle()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 8, 6);
        doc.Add(doc.Model, new RawCircle(new(2, 3, 0), 1, Up, 0));
        var session = Session(doc);
        var choices = Decisions(doc);
        var baseline = Verified(CadSectionImport.Derive(session, choices, Token));
        var result = Verified(CadSectionImport.Derive(session, choices with { ExperimentalSelectiveArcApproximation = true }, Token));
        Assert.Equal(baseline.Summary, result.Summary);
        Assert.Equal(baseline.Points.ToArray(), result.Points.ToArray());
        Assert.Equal(Assert.Single(baseline.Holes.Single().Segments), Assert.Single(result.Holes.Single().Segments));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoArcsThatShareBothEndsStayAnalytic(bool selective)
    {
        // Distinct circles have at most two common points. Here these are the two joints, although rounding keeps
        // neither circle from passing exactly through them.
        var doc = new CadPlacementDocument();
        RawVertex[] vertices = [Vertex(-1, 0) with { Bulge = RawField<double>.Stored(.5) },
            Vertex(1, 0) with { Bulge = RawField<double>.Stored(.3) }];
        doc.Add(doc.Model, new RawPolyline(RawPolylineKind.Lightweight, RawFrame.Object, 1,
            RawField<double>.Stored(0), RawField<RawVector>.Stored(Up), default, default, default, default, default, [.. vertices], [], null));
        var measured = SpanDraft.Engineering.CadSectionMeasurement.Import(Session(doc),
            Decisions(doc) with { ExperimentalSelectiveArcApproximation = selective }, Token);
        var snapshot = Verified(measured.Geometry);
        Assert.Equal(2, snapshot.Outer.Segments.Length);
        Assert.All(snapshot.Outer.Segments, segment => Assert.NotNull(segment.Arc));
        Assert.Equal(0, snapshot.Summary.ApproximationSegmentCount);
        Assert.Equal(0, snapshot.Summary.RepairBoundMeters);
        Near(CadDividedArcTests.Area(vertices.Select(v => (v.Point.X, v.Point.Y, v.Bulge.Value)).ToArray()), measured.Section!.Area.SquareMeters);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Original3F7BulgeStaysAnalyticWithinTheRoundingOfItsCoordinates(bool secondArc, bool selective)
    {
        const double elevation = 2000.000000000009;
        const double x = -7.8000000000286, y = 34.949988053412196;
        var doc = new CadPlacementDocument();
        AddLine(doc, new(x, y, 2000), new(-30, y, 2000));
        AddLine(doc, new(-30, y, 2000), new(-30, 0, 2000));
        AddLine(doc, new(-30, 0, 2000), new(x, 0, 2000));
        AddLine(doc, new(x, 0, 2000), new(x, y, 2000));
        // Original handle 3F7, segment 0, from vertices 3F8 and 3F9. Its ends miss the circle by more than 2^-47 of the
        // small radius, but by no more than the rounding of the coordinates.
        var start = Vertex(-18.34684788823017, 14.23223716722237) with
        { Bulge = RawField<double>.Stored(-0.4297215771585148) };
        var end = Vertex(-18.72184432919675, 14.45326059012814);
        if (secondArc)
            end = end with { Bulge = RawField<double>.Stored(-0.25) };
        RawVertex[] vertices = [start, end, Vertex(-19, 14.9), Vertex(-17, 14.9)];
        var polyline = doc.Add(doc.Model, new RawPolyline(RawPolylineKind.TwoDimensional, RawFrame.Object, 1,
            RawField<double>.Stored(elevation), RawField<RawVector>.Stored(Up), default, default, default, default, default,
            [.. vertices], [], null));
        var product = SpanDraft.Engineering.CadSectionMeasurement.Import(Session(doc, 0.00001), Decisions(doc, .001) with
        {
            ExperimentalXyPlaneReconciliation = true,
            ExperimentalPlaneToleranceMeters = 1e-7,
            ExperimentalSelectiveArcApproximation = selective,
        }, Token);
        var snapshot = Verified(product.Geometry);
        Assert.Equal(0, snapshot.Summary.ApproximationSegmentCount);
        Assert.Equal(0, snapshot.Summary.RepairBoundMeters);
        Assert.InRange(snapshot.Summary.ConversionBoundMeters, 0, 1e-15);

        var contour = Assert.Single(snapshot.Holes);
        Assert.Equal(4, contour.Segments.Length);
        Assert.Equal(secondArc ? 2 : 1, contour.Segments.Count(segment => segment.Arc.HasValue));
        var arc = Assert.Single(contour.Segments, segment => segment.Source == new ImportEntityId(polyline, sourceSegment: 0));
        CadMeterPoint[] ends = [snapshot.Points[arc.Start.Value], snapshot.Points[arc.End.Value]];
        Assert.Contains(new CadMeterPoint((start.Point.X - x) * .001, (start.Point.Y - y) * .001), ends);
        Assert.Contains(new CadMeterPoint((end.Point.X - x) * .001, (end.Point.Y - y) * .001), ends);
        double area = (-7.8000000000286 + 30) * y - Math.Abs(CadDividedArcTests.Area(
            vertices.Select(v => (v.Point.X, v.Point.Y, v.Bulge.HasValue ? v.Bulge.Value : 0)).ToArray()));
        Assert.Equal(area, product.Section!.Area.SquareMillimeters, area * 1e-13);
    }

    [Fact]
    public void ArcsNextToASplineFallBackToSourceChordsWithUnchangedEnds()
    {
        // The topology proof compares a spline with its neighbors through control hulls, which an analytic arc has not.
        // The arcs of the contour then take the certified approximation where it is enabled.
        var doc = new CadPlacementDocument();
        var polyline = doc.Add(doc.Model, new RawPolyline(RawPolylineKind.Lightweight, RawFrame.Object, 0,
            RawField<double>.Stored(0), RawField<RawVector>.Stored(Up), default, default, default, default, default,
            [Vertex(-1, 0) with { Bulge = RawField<double>.Stored(.3) }, Vertex(.1, -.9) with { Bulge = RawField<double>.Stored(.2) },
             Vertex(1, 0)], [], null));
        doc.Add(doc.Model, CadSplineEvaluationTests.Raw(2, [new(1, 0, 0), new(0, 1, 0), new(-1, 0, 0)], [0, 0, 0, 1, 1, 1]));
        var session = Session(doc);
        var refused = CadSectionImport.Derive(session, Decisions(doc), Token);
        Assert.Null(refused.Snapshot);
        Assert.Equal(CadSectionImportStatus.Blocked, refused.Status);

        var snapshot = Verified(CadSectionImport.Derive(session,
            Decisions(doc) with { ExperimentalSelectiveArcApproximation = true }, Token));
        Assert.All(snapshot.Outer.Segments, segment => Assert.Null(segment.Arc));
        Assert.InRange(snapshot.Summary.TotalBoundMeters, double.Epsilon, snapshot.Summary.ContourToleranceMeters);
        Assert.Equal(0, snapshot.Summary.RepairBoundMeters);
        // Without a plane frame of its own the section starts in the first proved point; compare the end distances.
        foreach (var (segment, length) in new[] { (0, double.Hypot(1.1, .9)), (1, double.Hypot(.9, .9)) })
        {
            var pieces = snapshot.Outer.Segments.Where(s => s.Source == new ImportEntityId(polyline, sourceSegment: segment)).ToArray();
            Assert.True(pieces.Length > 1);
            var ends = pieces.SelectMany(s => new[] { s.Start, s.End }).GroupBy(id => id).Where(group => group.Count() == 1)
                .Select(group => snapshot.Points[group.Key.Value]).ToArray();
            Assert.Equal(2, ends.Length);
            Near(length, double.Hypot(ends[0].X - ends[1].X, ends[0].Y - ends[1].Y));
        }
        double area = CadDividedArcTests.Area([(-1, 0, .3), (.1, -.9, .2), (1, 0, 0)]) + 2.0 / 3;
        Assert.InRange(Handoff(snapshot).Area.SquareMeters, area - .01, area + .01);
    }

    [Fact]
    public void ExperimentalParallelRectanglesRequireExplicitTolerance()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 8, 6);
        AddLine(doc, new(2, 2, .00001), new(6, 2, .00001));
        AddLine(doc, new(6, 2, .00001), new(6, 4, .00001));
        AddLine(doc, new(6, 4, .00001), new(2, 4, .00001));
        AddLine(doc, new(2, 4, .00001), new(2, 2, .00001));
        var session = Session(doc);
        var choices = Decisions(doc);
        Assert.Null(CadSectionImport.Derive(session, choices, Token).Snapshot);
        var enabled = choices with { ExperimentalXyPlaneReconciliation = true, ExperimentalPlaneToleranceMeters = .00002 };
        var result = CadSectionImport.Derive(session, enabled, Token);
        var snapshot = Verified(result);
        Assert.Single(snapshot.Holes);
        Near(40, Handoff(snapshot).Area.SquareMeters);
        Assert.Null(CadSectionImport.Derive(session, enabled with { ExperimentalPlaneToleranceMeters = .000001 }, Token).Snapshot);
    }

    [Fact]
    public void ExperimentalOptionDoesNotChangeAnAlreadyCoplanarSection()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 4, 2);
        var session = Session(doc);
        var choices = Decisions(doc);
        var baseline = Verified(CadSectionImport.Derive(session, choices, Token));
        var result = CadSectionImport.Derive(session, choices with
        { ExperimentalXyPlaneReconciliation = true, ExperimentalPlaneToleranceMeters = .001 }, Token);
        var enabled = Verified(result);
        Assert.Null(result.Candidate!.ExperimentalPlane);
        Assert.Equal(baseline.Points.ToArray(), enabled.Points.ToArray());
        Assert.Equal(baseline.Summary, enabled.Summary);
    }

    [Fact]
    public void ExperimentalParallelPlanesPreserveAnalyticHoleAndPhysicalBounds()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 8, 6);
        doc.Add(doc.Model, new RawCircle(new(4, 3, 0.00001), 1, Up, 0));
        var session = Session(doc);
        var choices = Decisions(doc);
        var original = CadSectionImport.Derive(session, choices, Token);
        Assert.Contains(original.Candidate!.Findings, f => f.Issue == CadCandidateIssue.PlaneRefused);
        var experiment = choices with { ExperimentalXyPlaneReconciliation = true, ExperimentalPlaneToleranceMeters = .00002 };
        var result = CadSectionImport.Derive(session, experiment, Token);
        var snapshot = Verified(result);
        Assert.True(Assert.Single(snapshot.Holes).Segments.Single().Arc!.Value.FullTurn);
        Near(48 - Math.PI, Handoff(snapshot).Area.SquareMeters);
        Assert.InRange(result.Candidate!.ExperimentalPlane!.ProjectionBoundMeters, .00001, .000010000000001);
        Assert.True(snapshot.Summary.TotalBoundMeters >= result.Candidate.ExperimentalPlane.ProjectionBoundMeters);
        var exhausted = CadSectionImport.Derive(Session(doc, .000001), experiment, Token);
        Assert.Null(exhausted.Snapshot);
        Assert.Contains(exhausted.Findings, f => f.Issue == CadSectionImportIssue.ToleranceUnrepresentable);
        var tooSmall = CadSectionImport.Derive(session, experiment with { ExperimentalPlaneToleranceMeters = .000001 }, Token);
        Assert.Null(tooSmall.Snapshot);
        var scaled = CadSectionImport.Derive(session, experiment with { Scale = new(doc.Model, .1) }, Token);
        Assert.NotNull(scaled.Snapshot);
        Assert.InRange(scaled.Candidate!.ExperimentalPlane!.ProjectionBoundMeters, .000001, .000001000000001);
    }

    [Fact]
    public void ExperimentalParallelPlanesRejectTiltAndIntersectingContours()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 4, 4);
        AddLine(doc, new(1, 1, .00001), new(3, 1, .00002));
        AddLine(doc, new(3, 1, .00002), new(3, 3, .00002));
        AddLine(doc, new(3, 3, .00002), new(1, 3, .00001));
        AddLine(doc, new(1, 3, .00001), new(1, 1, .00001));
        var choices = Decisions(doc) with { ExperimentalXyPlaneReconciliation = true, ExperimentalPlaneToleranceMeters = .001 };
        var tilted = CadSectionImport.Derive(Session(doc), choices, Token);
        Assert.Null(tilted.Snapshot);
        Assert.NotNull(tilted.Candidate!.ExperimentalPlaneRefusal);
        var overlap = new CadPlacementDocument();
        Rectangle(overlap, 0, 0, 4, 4);
        overlap.Add(overlap.Model, new RawCircle(new(4, 2, .00001), 1, Up, 0));
        var intersecting = CadSectionImport.Derive(Session(overlap), Decisions(overlap) with
        { ExperimentalXyPlaneReconciliation = true, ExperimentalPlaneToleranceMeters = .001 }, Token);
        Assert.Null(intersecting.Snapshot);
    }

    [Fact]
    public void FullCircleHasOneAnalyticalSegmentAndNoSourceEndpoint()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawCircle(default, 2, Up, 0));
        var result = CadSectionImport.Derive(Session(doc), Decisions(doc, .5), Token);
        var snapshot = Verified(result);
        var segment = Assert.Single(snapshot.Outer.Segments);
        Assert.Equal(segment.Start, segment.End);
        Assert.Empty(result.Candidate!.Nodes);
        var section = Handoff(snapshot);
        Near(Math.PI, section.Area.SquareMeters);
        Near(Math.PI / 4, section.GeometryProperties.Iy.MetersToTheFourth);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(90, true)]
    [InlineData(270, true)]
    public void ReflectedPlacedMajorArcRetainsAnalyticOrientation(int degrees, bool reflected)
    {
        var doc = new CadPlacementDocument();
        var definition = doc.Block();
        const double sweep = 4;
        doc.Add(definition, new RawArc(default, 1, new(0), new(sweep), Up, 0));
        doc.Add(doc.Model, Insert(definition, new(2, 3, 0), degrees * (Math.PI / 180),
            scale: reflected ? new(-1, 1, 1) : new(1, 1, 1)));
        var arc = Assert.IsType<PlacedConic>(Assert.Single(Session(doc).Placement.Curves));
        AddLine(doc, arc.End!.Value, arc.Start!.Value);
        var snapshot = Import(doc);
        var segment = Assert.Single(snapshot.Outer.Segments, s => s.Arc.HasValue);
        Assert.Equal(!reflected, segment.Arc!.Value.Counterclockwise);
        var section = Handoff(snapshot);
        var coreArc = Assert.Single(section.Geometry.OuterContour.Segments.OfType<SectionArc>());
        Near(sweep, Math.Abs(coreArc.SweepRadians));
        Near((sweep - Math.Sin(sweep)) / 2, section.Area.SquareMeters);
    }

    [Fact]
    public void ProvenNormalizationUsesOneCanonicalArcLineJoint()
    {
        var doc = new CadPlacementDocument();
        var definition = doc.Block();
        var arc = doc.Add(definition, new RawArc(new(-2, 0, 0), 2, new(0), new(1), Up, 0));
        var insert = doc.Add(doc.Model, Insert(definition, new(Math.ScaleB(1, -54), 0, 0)));
        var placed = Assert.IsType<PlacedConic>(Assert.Single(Session(doc).Placement.Curves));
        var end = placed.End!.Value;
        // Put both line and arc under the same affine placement. The exact local end is represented
        // by a root-space connector at the ARC end, while the other endpoint needs the owner-point proof.
        doc.Add(definition, Line(0, 0, 0, -1));
        AddLine(doc, new(Math.ScaleB(1, -54), -1, 0), end);
        var result = CadSectionImport.Derive(Session(doc), Decisions(doc), Token);
        var snapshot = Verified(result);
        Assert.Equal(1, snapshot.Summary.NormalizationCount);
        Assert.True(snapshot.Summary.NormalizationBoundMeters >= Math.ScaleB(1, -54));
        Assert.Equal(new ImportEntityId(arc, [new(insert, 0, 0)]), Assert.Single(snapshot.Outer.Segments, s => s.Arc != null).Source);
        Handoff(snapshot);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArcMergeRequiresTheOriginalSweepBranchEvenForAnExactCircleTarget(bool wrongBranch)
    {
        var doc = new CadPlacementDocument();
        var arc = doc.Add(doc.Model, new RawArc(default, 1, new(0), new(1), Up, 0));
        var placed = Assert.IsType<PlacedConic>(Assert.Single(Session(doc).Placement.Curves));
        var target = new PlacedPoint(0, wrongBranch ? 1 : -1, 0);
        var connector = AddLine(doc, placed.End!.Value, target);
        var session = Session(doc);
        var decisions = Decisions(doc) with
        {
            Merges = [new(new(new(arc), ImportEndpoint.Start), new(new(connector), ImportEndpoint.End))],
            RepairLimitMeters = 3,
            Revision = session.Revision,
        };
        var result = CadSectionImport.Derive(session, decisions, Token);
        Assert.Single(result.Candidate!.Merges);
        if (wrongBranch)
        {
            Assert.Null(result.Snapshot);
            Assert.Contains(result.Findings, f => f.Issue == CadSectionImportIssue.ArcSweepChanged);
        }
        else
        {
            var snapshot = Verified(result);
            Near(1 + Math.PI / 2, Assert.Single(Handoff(snapshot).Geometry.OuterContour.Segments.OfType<SectionArc>()).SweepRadians);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LineMergeAndGapCloseReachCore(bool gap)
    {
        var doc = new CadPlacementDocument();
        var a = doc.Add(doc.Model, Line(0, 0, 3, 0));
        doc.Add(doc.Model, Line(3, 0, 3, 2));
        var c = doc.Add(doc.Model, Line(3, 2, 0, 2));
        var start = new ImportEndpointId(new(a), ImportEndpoint.Start);
        var end = new ImportEndpointId(new(c), ImportEndpoint.End);
        var choices = Decisions(doc);
        if (gap)
            choices = choices with { GapCloses = [new(start, end)] };
        else
        {
            var d = doc.Add(doc.Model, Line(0, 2, 0, .1));
            choices = choices with { Merges = [new(new(new(d), ImportEndpoint.End), start)] };
        }
        var session = Session(doc);
        var stale = CadSectionImport.Derive(session, choices, Token);
        Assert.Contains(stale.Findings, f => f.Issue == CadSectionImportIssue.StaleDecisionRevision);
        choices = choices with { Revision = session.Revision };
        var unconfirmed = CadSectionImport.Derive(session, choices, Token);
        Assert.Contains(unconfirmed.Findings, f => f.Issue == CadSectionImportIssue.RepairLimitRequired);
        var tooSmall = CadSectionImport.Derive(session, choices with { RepairLimitMeters = .01 }, Token);
        Assert.Contains(tooSmall.Findings, f => f.Issue == CadSectionImportIssue.RepairLimitExceeded);
        choices = choices with { RepairLimitMeters = gap ? 2 : .1 };
        var snapshot = Verified(CadSectionImport.Derive(session, choices, Token));
        Near(gap ? 2 : .1, snapshot.Summary.RepairBoundMeters);
        Assert.Equal(gap ? 1 : 0, snapshot.Summary.GapCloseCount);
        Assert.Equal(gap ? 0 : 1, snapshot.Summary.MergeCount);
        Near(6, Handoff(snapshot).Area.SquareMeters);
    }

    [Fact]
    public void ExplicitSameSpaceFitOnlyExclusionIsRespectedBySelectiveDerivation()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 3, 2);
        var fit = doc.Add(doc.Model, Fit());
        var session = Session(doc);
        var decisions = Decisions(doc);
        var blocked = CadSectionImport.Derive(session, decisions, Token);
        Assert.Equal(CadSectionImportStatus.Blocked, blocked.Status);
        Assert.Contains(blocked.Candidate!.Source!.Findings, f => f.Issue == CadSourceIssue.FitOnlyUnqualified);
        decisions = decisions with { Classification = decisions.Classification.Add(new(fit), CadClassificationDecision.Exclude) };
        var snapshot = Verified(CadSectionImport.Derive(session, decisions, Token));
        Assert.All(snapshot.Outer.Segments, s => Assert.NotEqual(fit, s.Source?.Entity));
        Near(6, Handoff(snapshot).Area.SquareMeters);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0.00001, false)]
    [InlineData(0.00001, true)]
    public void ToleranceConnectionsPreserveExactRingsAndCheckTheRepairedBoundary(double gap, bool crosses)
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, Line(0, 0, 2, crosses ? 2 : 0));
        doc.Add(doc.Model, Line(2, crosses ? 2 : 0, 2, crosses ? 0 : 2));
        doc.Add(doc.Model, Line(2, crosses ? 0 : 2, 0, 2));
        doc.Add(doc.Model, Line(0, 2, gap, gap));
        var session = Session(doc);
        var decisions = Decisions(doc) with { Revision = session.Revision, ConnectionToleranceMeters = .000015 };
        var baseline = CadSectionImport.Derive(session, decisions, Token);
        var proposals = baseline.Candidate!.ConnectionProposals!;
        if (gap == 0)
        {
            Assert.Empty(proposals.Items);
            var original = Verified(CadSectionImport.Derive(session, decisions with { ConnectionToleranceMeters = null }, Token));
            Assert.Equal(original.Outer.Segments.ToArray(), Verified(baseline).Outer.Segments.ToArray());
            return;
        }

        Assert.Contains(baseline.Candidate.Findings, f => f.Issue == CadCandidateIssue.OpenChain);
        Assert.Single(proposals.Items);
        Assert.Equal(CadConnectionKind.EndpointMerge, proposals.Items[0].Kind);
        var confirmed = decisions with { Connections = new(proposals, [0], false) };
        var result = CadSectionImport.Derive(session, confirmed, Token);
        if (crosses)
            Assert.Contains(result.Findings, f => f.Issue == CadSectionImportIssue.InvalidBoundary);
        else
            Assert.Equal(4, Verified(result).Outer.Segments.Length);
        Assert.Contains(CadSectionImport.Derive(session, confirmed with { ConnectionToleranceMeters = .0002 }, Token)
            .Candidate!.Findings, f => f.Issue == CadCandidateIssue.StaleConnections);
        Assert.Contains(CadSectionImport.Derive(session, confirmed with { Scale = new(doc.Model, 2) }, Token)
            .Candidate!.Findings, f => f.Issue == CadCandidateIssue.StaleConnections);
        var explicitSelection = session.Placement.Entities.Select(e => e.Id).ToImmutableHashSet();
        Assert.Contains(CadSectionImport.Derive(session, confirmed with { SelectedElements = explicitSelection }, Token)
            .Candidate!.Findings, f => f.Issue == CadCandidateIssue.StaleConnections);
        Assert.Contains(CadSectionImport.Derive(Session(doc), confirmed, Token).Findings,
            f => f.Issue == CadSectionImportIssue.StaleDecisionRevision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CloseNestedBoundariesKeepAmbiguousJoinsOpen(bool openInner)
    {
        const double wall = .00002;
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, Line(0, 0, 2, 0));
        doc.Add(doc.Model, Line(2, 0, 2, 2));
        doc.Add(doc.Model, Line(2, 2, 0, 2));
        doc.Add(doc.Model, Line(0, 2, 0, .00001));
        doc.Add(doc.Model, Line(wall, wall, 1, wall));
        doc.Add(doc.Model, Line(1, wall, 1, 1));
        doc.Add(doc.Model, Line(1, 1, wall, 1));
        doc.Add(doc.Model, Line(wall, 1, wall, openInner ? wall + .00001 : wall));
        var session = Session(doc);
        var decisions = Decisions(doc) with { Revision = session.Revision, ConnectionToleranceMeters = .0001 };
        var candidate = CadContourCandidate.Derive(session, decisions, Token);
        Assert.Empty(candidate.ConnectionProposals!.Items);
        Assert.True(candidate.ConnectionProposals.ConflictCount >= 2);
        Assert.Contains(candidate.Findings, f => f.Issue == CadCandidateIssue.OpenChain);
        var outside = CadContourCandidate.Derive(session, decisions with { ConnectionToleranceMeters = .000001 }, Token);
        Assert.Empty(outside.ConnectionProposals!.Items);
        Assert.Equal(0, outside.ConnectionProposals.ConflictCount);
        Assert.Contains(outside.Findings, f => f.Issue == CadCandidateIssue.OpenChain);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfirmedCircularConnectionsUseSourceChordsAndReserveTheRepairBudget(bool overlaps)
    {
        const double angle = .00001;
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawArc(default, 1, new(angle), new(Math.PI - angle), Up, 0));
        double start = overlaps ? 2 * angle : Math.PI + angle;
        double end = overlaps ? Math.PI - 2 * angle : Math.Tau - angle;
        doc.Add(doc.Model, new RawArc(default, 1, new(start), new(end), Up, 0));
        var session = Session(doc);
        var decisions = Decisions(doc) with { Revision = session.Revision, ConnectionToleranceMeters = .0001 };
        var proposals = CadContourCandidate.Derive(session, decisions, Token).ConnectionProposals!;
        Assert.Equal(2, proposals.Items.Length);
        Assert.All(proposals.Items, p => Assert.Equal(CadConnectionKind.Approximation, p.Kind));
        var confirmed = decisions with { Connections = new(proposals, [0, 1], false) };
        Assert.Null(CadSectionImport.Derive(session, confirmed, Token).Snapshot);
        confirmed = confirmed with { Connections = confirmed.Connections! with { AllowApproximation = true } };
        var result = CadSectionImport.Derive(session, confirmed, Token);
        if (overlaps)
        {
            Assert.Null(result.Snapshot);
            Assert.Contains(result.Findings, f => f.Issue == CadSectionImportIssue.InvalidBoundary);
            return;
        }

        var snapshot = Verified(result);
        Assert.All(snapshot.Outer.Segments, s => Assert.Null(s.Arc));
        Assert.True(snapshot.Summary.RepairBoundMeters > .000019);
        Assert.True(snapshot.Summary.Stage5BoundMeters > 0);
        Assert.InRange(snapshot.Summary.TotalBoundMeters,
            snapshot.Summary.RepairBoundMeters + snapshot.Summary.Stage5BoundMeters,
            snapshot.Summary.ContourToleranceMeters);
        Assert.InRange(Handoff(snapshot).Area.SquareMeters, Math.PI - .005, Math.PI + .005);

        var tight = Session(doc, tolerance: .00001);
        decisions = decisions with { Revision = tight.Revision };
        proposals = CadContourCandidate.Derive(tight, decisions, Token).ConnectionProposals!;
        var overBudget = CadSectionImport.Derive(tight, decisions with { Connections = new(proposals, [0, 1], true) }, Token);
        Assert.Contains(overBudget.Findings, f => f.Issue == CadSectionImportIssue.ToleranceUnrepresentable);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfirmedQuarterPreservesARealTangentAndRejectsAnAdditionalCircleRoot(bool intrudes)
    {
        var doc = new CadPlacementDocument();
        var arc = doc.Add(doc.Model, new RawArc(default, 1, new(0.000001), new(Math.PI / 2 + 0.000001), Up, 0));
        var first = doc.Add(doc.Model, Line(0, 1, -1, 1));
        doc.Add(doc.Model, Line(-1, 1, -1, -1));
        double x = intrudes ? 0.99999 : 1;
        double y = intrudes ? 0.5 : -1;
        doc.Add(doc.Model, Line(-1, -1, x, y));
        var last = doc.Add(doc.Model, Line(x, y, 1.00001, 0));
        var session = Session(doc);
        var decisions = Decisions(doc) with
        {
            Revision = session.Revision,
            RepairLimitMeters = .001,
            QuarterArcRepairs = [new(new(arc), 0, new(new(last), ImportEndpoint.End),
                new(new(first), ImportEndpoint.Start))],
        };
        var proposalDecisions = decisions with { QuarterArcRepairs = [], ConnectionToleranceMeters = .001 };
        var proposals = CadContourCandidate.Derive(session, proposalDecisions, Token).ConnectionProposals!;
        Assert.Equal(2, proposals.Items.Length);
        Assert.Single(proposals.QuarterArcRepairs);
        var automatic = CadSectionImport.Derive(session,
            proposalDecisions with { Connections = new(proposals, [0, 1], true) }, Token);
        Assert.Equal(intrudes ? CadSectionImportStatus.Blocked : CadSectionImportStatus.Verified, automatic.Status);

        var result = CadSectionImport.Derive(session, decisions, Token);
        if (intrudes)
        {
            Assert.Equal(CadSectionImportStatus.Blocked, result.Status);
            Assert.Null(result.Snapshot);
            Assert.Contains(result.Findings, f => f.Issue == CadSectionImportIssue.InvalidBoundary && f.Subject == new ImportEntityId(arc));
        }
        else
        {
            var snapshot = Verified(result);
            Assert.Equal(1, snapshot.Summary.QuarterArcRepairCount);
            Assert.Equal(0, snapshot.Summary.ApproximationSegmentCount);
            Assert.InRange(snapshot.Summary.RepairBoundMeters, 1e-5, .001);
            Near(3 + Math.PI / 4, Handoff(snapshot).Area.SquareMeters);
        }
    }

    [Fact]
    public void ExcludedSpaceFitOnlyCannotLeakIntoStageFive()
    {
        var doc = new CadPlacementDocument();
        var paper = doc.Block(RawBlockKind.PaperSpace);
        Rectangle(doc, 0, 0, 3, 2);
        doc.Add(paper, Fit());
        Near(6, Handoff(Import(doc)).Area.SquareMeters);
    }

    [Fact]
    public void SelectedStageFiveCurveIdentityIncludesPolylineSourceSegment()
    {
        var doc = new CadPlacementDocument();
        var poly = doc.Add(doc.Model, new RawPolyline(RawPolylineKind.Lightweight, RawFrame.Object, 0,
            RawField<double>.Stored(0), RawField<RawVector>.Stored(Up), default, default, default, default, default,
            [Vertex(0, 0), Vertex(1, 0), Vertex(1, 1)], [], null));
        var selected = new ImportEntityId(poly, sourceSegment: 1);
        var placement = Session(doc).Placement;
        var result = CadCurveDerivation.DeriveSelected(placement, [selected], .1, Token);
        Assert.Equal(selected, Assert.Single(result.ExactCurves).Id);
        Assert.Equal(CadCurveDerivationStatus.Complete, result.Status);
        Assert.Equal(CadCurveIssue.SelectedSourceUnavailable, Assert.Single(CadCurveDerivation.DeriveSelected(
            placement, [new(poly, sourceSegment: 9)], .1, Token).Diagnostics).Issue);
    }

    [Fact]
    public void MaterialRegionSelectionUsesAnyStableOuterSourceAndReportsStaleOrHole()
    {
        var doc = new CadPlacementDocument();
        var selected = Rectangle(doc, 10, 0, 3, 2);
        var outer = Rectangle(doc, 0, 0, 5, 5);
        var hole = doc.Add(doc.Model, new RawCircle(new(2, 2, 0), 1, Up, 0));
        var session = Session(doc);
        var choices = Decisions(doc);
        Assert.Equal(2, CadSectionImport.Derive(session, choices, Token).Regions.Length);
        var selectedResult = Verified(CadSectionImport.Derive(session, choices with
            { OuterBoundarySource = new(new RawEntityId(selected.Value + 2)) }, Token));
        Assert.Empty(selectedResult.Holes);
        Assert.Equal(4, selectedResult.Points.Length);
        Near(6, Handoff(selectedResult).Area.SquareMeters);
        Assert.Single(Verified(CadSectionImport.Derive(session, choices with { OuterBoundarySource = new(outer) }, Token)).Holes);
        Assert.Contains(CadSectionImport.Derive(session, choices with { OuterBoundarySource = new(hole) }, Token).Findings,
            f => f.Issue == CadSectionImportIssue.InvalidMaterialSelection);
        Assert.Contains(CadSectionImport.Derive(session, choices with { OuterBoundarySource = new(new(987)) }, Token).Findings,
            f => f.Issue == CadSectionImportIssue.StaleMaterialSelection);
    }

    [Theory]
    [InlineData(CadDrawingUnit.Millimeter, 1, 1, .001)]
    [InlineData(CadDrawingUnit.Millimeter, 1, 2, .002)]
    [InlineData(CadDrawingUnit.Millimeter, 2, 1, .0005)]
    [InlineData(CadDrawingUnit.Inch, 1, 1, .0254)]
    public void AutomaticPreparationUsesDrawingScale(CadDrawingUnit unit, double drawing, double actual, double expected)
    {
        Assert.True(new CadDrawingScale(unit, drawing, actual).TryMetersPerDrawingUnit(out var factor));
        Assert.Equal(expected, factor);
        Assert.False(new CadDrawingScale(unit, 0, actual).TryMetersPerDrawingUnit(out _));
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 4, 2);
        var session = Session(doc);
        var options = new CadPreparationTolerances(1e-7, 1e-7);
        var choices = new CadImportDecisions { Scale = new(doc.Model, factor) };
        var phases = new ImportPhases();
        var measured = SpanDraft.Engineering.CadSectionMeasurement.ImportAutomatic(session, choices, options,
            progress: phases, cancellationToken: Token);
        var first = measured.Geometry;
        var snapshot = Verified(first);
        Assert.Null(first.Candidate!.Preparation);
        Assert.Null(first.Candidate.ExperimentalPlane);
        Assert.Null(first.Candidate.ConnectionProposals);
        Assert.Equal(0, snapshot.Summary.ApproximationSegmentCount);
        Assert.Equal(new[] { CadImportPhase.Analyze, CadImportPhase.Plane, CadImportPhase.Conversion,
            CadImportPhase.Topology, CadImportPhase.Core }, phases.Items);
        Near(8 * factor * factor, measured.Section!.Area.SquareMeters);
        var again = Verified(CadSectionImport.DeriveAutomatic(session, choices, options, cancellationToken: Token));
        Assert.Equal(snapshot.Points.ToArray(), again.Points.ToArray());
        Assert.Equal(snapshot.Summary, again.Summary);
    }

    [Fact]
    public void AutomaticPreparationInfersTheSpaceAndScalesPlacedInstancesOnlyOnce()
    {
        var doc = new CadPlacementDocument();
        var definition = doc.Block();
        var edges = new[]
        {
            doc.Add(definition, Line(0, 0, 4, 0)), doc.Add(definition, Line(4, 0, 4, 2)),
            doc.Add(definition, Line(4, 2, 0, 2)), doc.Add(definition, Line(0, 2, 0, 0)),
        };
        var insert = doc.Add(doc.Model, Insert(definition, scale: new(2, 2, 2)));
        var paper = doc.Block(RawBlockKind.PaperSpace);
        var other = doc.Add(paper, Line(0, 0, 1, 0));
        var session = Session(doc);
        var selection = edges.Select(id => new ImportEntityId(id, [new(insert, 0, 0)])).ToImmutableHashSet();
        var choices = new CadImportDecisions { SelectedElements = selection };
        var scale = new CadDrawingScale(CadDrawingUnit.Millimeter, 2, 1);
        var options = new CadPreparationTolerances(1e-7, 1e-7);
        var section = CadSectionImport.DeriveAutomatic(session, choices, scale, options, cancellationToken: Token);
        Near(8 * .001 * .001, Handoff(Verified(section)).Area.SquareMeters);
        Assert.Equal(doc.Model, section.Candidate!.Source!.Space);
        var ambiguous = CadSectionImport.DeriveAutomatic(session, choices with { SelectedElements = selection.Add(new(other)) },
            scale, options, cancellationToken: Token);
        Assert.Equal(CadSectionImportIssue.DrawingSpaceSelectionRequired, Assert.Single(ambiguous.Findings).Issue);
    }

    [Fact]
    public void AutomaticPreparationAppliesSmallRepairsAndRejectsStaleDecisions()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, Line(0, 0, 4, 0));
        doc.Add(doc.Model, Line(4, 0, 4, 4));
        doc.Add(doc.Model, Line(4, 4, 0, 4));
        doc.Add(doc.Model, Line(0, 4, 0, .00005));
        var session = Session(doc, 1e-5);
        var choices = Decisions(doc, .001);
        var options = new CadPreparationTolerances(1e-7, 1e-7);
        var automatic = CadSectionImport.DeriveAutomatic(session, choices, options, cancellationToken: Token);
        var snapshot = Verified(automatic);
        var plan = Assert.IsType<CadPreparationPlan>(automatic.Candidate!.Preparation);
        Assert.Equal(Assert.Single(plan.Connections.Items), Assert.Single(automatic.Candidate.AppliedConnections));
        Assert.Empty(plan.DecisionRequired);
        Assert.False(automatic.Candidate.DecisionPending);
        var approval = new CadPreparationApproval(plan, [0]);
        var approved = Verified(CadSectionImport.DeriveAutomatic(session, choices, options, approval, cancellationToken: Token));
        Assert.Equal(snapshot.Points.AsEnumerable(), approved.Points);
        Assert.Equal(snapshot.Summary, approved.Summary);
        Assert.InRange(snapshot.Summary.RepairBoundMeters, 5e-8, options.ConnectionMeters);
        Assert.InRange(snapshot.Summary.TotalBoundMeters, snapshot.Summary.RepairBoundMeters, 1e-5);
        var wrongScale = CadSectionImport.DeriveAutomatic(session, Decisions(doc, .0005), options, approval, cancellationToken: Token);
        Assert.Equal(CadSectionImportIssue.StalePreparationApproval, Assert.Single(wrongScale.Findings).Issue);
        var declined = CadSectionImport.DeriveAutomatic(session, choices, options, new(plan, []), cancellationToken: Token);
        Assert.Null(declined.Snapshot);
        Assert.Empty(declined.Candidate!.AppliedConnections);
        Assert.Equal(new[] { CadOpenEndReason.Excluded, CadOpenEndReason.Excluded }, declined.Candidate.OpenEnds.Select(end => end.Reason));
        var stale = CadSectionImport.DeriveAutomatic(session, choices, new(2e-7, 1e-7), approval, cancellationToken: Token);
        Assert.Equal(CadSectionImportIssue.StalePreparationApproval, Assert.Single(stale.Findings).Issue);
        var changed = session.WithParameters(new CadImportParameters(1e-6));
        Assert.Same(session.Placement, changed.Placement);
        Assert.Equal(CadSectionImportIssue.StalePreparationApproval,
            Assert.Single(CadSectionImport.DeriveAutomatic(changed, choices, options, approval, cancellationToken: Token).Findings).Issue);
        Assert.Equal(CadSectionImportStatus.Cancelled,
            CadSectionImport.DeriveAutomatic(session, choices, options, cancellationToken: new(true)).Status);
    }

    [Fact]
    public void AutomaticPreparationPreservesSourceLossAndResourceLimits()
    {
        var doc = new CadPlacementDocument();
        var entity = Rectangle(doc, 0, 0, 8, 6);
        var clean = Session(doc);
        var choices = Decisions(doc, .001) with
        {
            AutomaticPreparation = new(new(1e-7, 1e-7), null, null),
            ExperimentalSelectiveArcApproximation = true,
        };
        var limited = SectionImportRun.Run(clean, choices, clean.Placement.Charged + 32, Token);
        Assert.Equal(CadSectionImportStatus.ResourceFailure, limited.Status);
        Assert.Null(limited.Snapshot);
        doc.Lose(entity, CadImpact.ContourCompletenessUncertain);
        var blocked = CadSectionImport.DeriveAutomatic(Session(doc), Decisions(doc, .001), new(1e-7, 1e-7),
            cancellationToken: Token);
        Assert.Equal(CadSectionImportStatus.Blocked, blocked.Status);
        Assert.Null(blocked.Candidate?.Preparation);
        Assert.Null(blocked.Snapshot);
    }

    [Fact]
    public void AutomaticPreparationKeepsPlaneShiftAndConnectionRepairSeparate()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 8, 6);
        AddLine(doc, new(2, 2, .00005), new(6, 2, .00005));
        AddLine(doc, new(6, 2, .00005), new(6, 4, .00005));
        AddLine(doc, new(6, 4, .00005), new(2, 4, .00005));
        AddLine(doc, new(2, 4, .00005), new(2, 2.00005, .00005));
        var result = CadSectionImport.DeriveAutomatic(Session(doc, 1e-5), Decisions(doc, .001), new(1e-7, 1e-7),
            cancellationToken: Token);
        Assert.Equal(CadSectionImportStatus.Blocked, result.Status);
        Assert.Null(result.Candidate!.Preparation);
        Assert.Null(result.Candidate.ConnectionProposals);
        Assert.NotEmpty(result.Candidate.ExperimentalPlaneRefusal!);
    }

    [Fact]
    public void AutomaticPreparationAppliesPlaneShiftOnlyWithinBothBudgets()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 8, 6);
        doc.Add(doc.Model, new RawCircle(new(4, 3, .00005), 1, Up, 0));
        var session = Session(doc, 1e-5);
        var choices = Decisions(doc, .001);
        var options = new CadPreparationTolerances(1e-7, 1e-7);
        var result = CadSectionImport.DeriveAutomatic(session, choices, options, cancellationToken: Token);
        var snapshot = Verified(result);
        Assert.Single(snapshot.Holes);
        Assert.Null(result.Candidate!.Preparation);
        var plane = Assert.IsType<CadExperimentalPlaneEvidence>(result.Candidate.ExperimentalPlane);
        Assert.InRange(plane.ProjectionBoundMeters, 5e-8, options.PlaneMeters);
        Assert.InRange(snapshot.Summary.TotalBoundMeters,
            plane.ProjectionBoundMeters + snapshot.Summary.ConversionBoundMeters, 1e-5);
        var outsidePlaneTolerance = CadSectionImport.DeriveAutomatic(session, choices, new(1e-7, 1e-8), cancellationToken: Token);
        Assert.Equal(CadSectionImportStatus.Blocked, outsidePlaneTolerance.Status);
        Assert.Null(outsidePlaneTolerance.Snapshot);
        Assert.Contains("Toleranz", outsidePlaneTolerance.Candidate!.ExperimentalPlaneRefusal);
        var outsideContourBudget = CadSectionImport.DeriveAutomatic(
            session.WithParameters(new CadImportParameters(1e-8)), choices, options, cancellationToken: Token);
        Assert.Equal(CadSectionImportStatus.Blocked, outsideContourBudget.Status);
        Assert.Null(outsideContourBudget.Snapshot);
        Assert.Contains("Konturbudget", outsideContourBudget.Candidate!.ExperimentalPlaneRefusal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutomaticPreparationRejectsTiltedOrTouchingProjectedContours(bool tilted)
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 8, 6);
        doc.Add(doc.Model, tilted
            ? new RawCircle(new(4, 3, .00005), 1, new(0, .1, 1), 0)
            : new RawCircle(new(1, 3, .00005), 1, Up, 0));
        var result = CadSectionImport.DeriveAutomatic(Session(doc, 1e-5), Decisions(doc, .001), new(1e-7, 1e-7),
            cancellationToken: Token);
        Assert.Equal(CadSectionImportStatus.Blocked, result.Status);
        Assert.Null(result.Snapshot);
        Assert.Null(result.Candidate!.Preparation);
        if (tilted)
            Assert.Null(result.Candidate.ExperimentalPlane);
        else
        {
            Assert.NotNull(result.Candidate.ExperimentalPlane);
            Assert.Contains(result.Findings, finding => finding.Issue == CadSectionImportIssue.BoundaryRelationshipUnproved);
        }
    }

    [Fact]
    public void ApproximationCountDescribesTheSelectedMaterialRegion()
    {
        var doc = new CadPlacementDocument();
        var outer = Rectangle(doc, 0, 0, 5, 5);
        var ellipse = doc.Add(doc.Model, new RawEllipse(new(10, 0, 0), new(1, 0, 0), .5, 0, Math.Tau, Up, default));
        var session = Session(doc);
        var choices = Decisions(doc);
        var rectangular = Verified(CadSectionImport.Derive(session, choices with { OuterBoundarySource = new(outer) }, Token));
        Assert.Equal(4, rectangular.Outer.Segments.Length);
        Assert.Equal(0, rectangular.Summary.ApproximationSegmentCount);
        var curved = Verified(CadSectionImport.Derive(session, choices with { OuterBoundarySource = new(ellipse) }, Token));
        Assert.Equal(curved.Outer.Segments.Length, curved.Summary.ApproximationSegmentCount);
        Assert.True(curved.Summary.ApproximationSegmentCount > 4);
    }

    [Fact]
    public void NestedMaterialIslandIsASeparateCandidate()
    {
        var doc = new CadPlacementDocument();
        var outer = Rectangle(doc, 0, 0, 10, 10);
        Rectangle(doc, 2, 2, 6, 6);
        var island = Rectangle(doc, 4, 4, 2, 2);
        var session = Session(doc);
        var choices = Decisions(doc);
        var pending = CadSectionImport.Derive(session, choices, Token);
        Assert.Null(pending.Snapshot);
        Assert.Equal(2, pending.Regions.Length);
        var selected = Verified(CadSectionImport.Derive(session, choices with { OuterBoundarySource = new(outer) }, Token));
        Assert.Single(selected.Holes);
        Near(64, Handoff(selected).Area.SquareMeters);
        Near(4, Handoff(Verified(CadSectionImport.Derive(session, choices with
            { OuterBoundarySource = new(island) }, Token))).Area.SquareMeters);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TouchingOrOverlappingRingsAreNotHoles(bool overlapping)
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 4, 4);
        doc.Add(doc.Model, new RawCircle(new(overlapping ? 3.5 : 3, 2, 0), 1, Up, 0));
        var result = CadSectionImport.Derive(Session(doc), Decisions(doc), Token);
        Assert.Null(result.Snapshot);
        Assert.Contains(result.Findings, f => f.Issue == CadSectionImportIssue.BoundaryRelationshipUnproved);
    }

    [Fact]
    public void AClosedSelfIntersectingRingIsBlockedBeforeHandoff()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, Line(0, 0, 2, 2));
        doc.Add(doc.Model, Line(2, 2, 0, 2));
        doc.Add(doc.Model, Line(0, 2, 2, 0));
        doc.Add(doc.Model, Line(2, 0, 0, 0));
        var session = Session(doc);
        foreach (bool experimental in new[] { false, true })
        {
            var result = CadSectionImport.Derive(session, Decisions(doc) with { ExperimentalSelectiveArcApproximation = experimental }, Token);
            Assert.Null(result.Snapshot);
            Assert.Contains(result.Findings, f => f.Issue == CadSectionImportIssue.InvalidBoundary);
        }
    }

    [Theory]
    [InlineData(-.02, false)]
    [InlineData(0, false)]
    [InlineData(.02, true)]
    public void ContinuousEllipseMustClearTheSelectedOuterBoundary(double clearance, bool accepted)
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, Line(-18, 13 + clearance, 30, -5 + clearance));
        doc.Add(doc.Model, Line(30, -5 + clearance, 24, -21));
        doc.Add(doc.Model, Line(24, -21, -24, -3));
        doc.Add(doc.Model, Line(-24, -3, -18, 13 + clearance));
        // The unshifted upper line has outward normal (3, 8). Its exact contact is (6, 4).
        doc.Add(doc.Model, new RawEllipse(default, new(10, 0, 0), .5, 0, Math.Tau, Up, default));
        var result = CadSectionImport.Derive(Session(doc, .01), Decisions(doc), Token);
        if (!accepted)
        {
            Assert.Equal(CadSectionImportStatus.Blocked, result.Status);
            Assert.Contains(result.Findings, f => f.Issue == CadSectionImportIssue.BoundaryRelationshipUnproved);
            Assert.Null(result.Snapshot);
        }
        else
        {
            var snapshot = Verified(result);
            Assert.Single(snapshot.Holes);
            Handoff(snapshot);
        }
    }

    [Fact]
    public void SelectedRectangleIgnoresASeparateElevatedRingButRetainsAPossibleHoleOnAnotherPlane()
    {
        var doc = new CadPlacementDocument();
        var outer = Rectangle(doc, 0, 0, 5, 5);
        var remote = doc.Add(doc.Model, new RawCircle(new(20, 20, 3), 1, Up, 0));
        var choices = Decisions(doc) with { OuterBoundarySource = new(outer) };
        var accepted = Verified(CadSectionImport.Derive(Session(doc), choices, Token));
        Assert.All(accepted.Outer.Segments, edge => Assert.NotEqual(remote, edge.Source?.Entity));
        Assert.Empty(accepted.Holes);
        Near(25, Handoff(accepted).Area.SquareMeters);

        doc.Add(doc.Model, new RawCircle(new(2, 2, 3), 1, Up, 0));
        var refused = CadSectionImport.Derive(Session(doc), choices, Token);
        Assert.Null(refused.Snapshot);
        Assert.Contains(refused.Candidate!.Findings, f => f.Issue == CadCandidateIssue.PlaneRefused);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CubicLoopAndSecondIntersectionWithItsClosingLineRefuse(bool internalLoop)
    {
        var doc = new CadPlacementDocument();
        if (internalLoop)
        {
            // The curve takes exactly the same point at parameters 1/4 and 3/4.
            doc.Add(doc.Model, CadSplineEvaluationTests.Raw(3,
                [new(24, -9, 0), new(-8, 13, 0), new(-8, -13, 0), new(24, 9, 0)], [0, 0, 0, 0, 1, 1, 1, 1]));
            doc.Add(doc.Model, Line(24, 9, 24, -9));
        }
        else
        {
            // The interior parameter 1/2 is on the adjacent closure segment.
            doc.Add(doc.Model, CadSplineEvaluationTests.Raw(3,
                [new(0, 0, 0), new(1, 3, 0), new(2, -3, 0), new(3, 0, 0)], [0, 0, 0, 0, 1, 1, 1, 1]));
            doc.Add(doc.Model, Line(3, 0, 5, -2));
            doc.Add(doc.Model, Line(5, -2, 4, 0));
            doc.Add(doc.Model, Line(4, 0, 0, 0));
        }
        var result = CadSectionImport.Derive(Session(doc, .01), Decisions(doc), Token);
        Assert.Equal(CadSectionImportStatus.Blocked, result.Status);
        Assert.Null(result.Snapshot);
        Assert.Contains(result.Findings, f => f.Issue is CadSectionImportIssue.InvalidBoundary or CadSectionImportIssue.CurveDerivationRefused);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThinEllipticalWallRefinesOnlyConflictingHullsAndKeepsItsHole(bool automatic)
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawEllipse(default, new(10, 0, 0), .5, 0, Math.Tau, Up, default));
        doc.Add(doc.Model, new RawEllipse(default, new(9.999, 0, 0), 4.999 / 9.999, 0, Math.Tau, Up, default));
        var session = Session(doc, .00001);
        var decisions = Decisions(doc, .001);
        var snapshot = Verified(automatic
            ? CadSectionImport.DeriveAutomatic(session, decisions, new(1e-7, 1e-7), cancellationToken: Token)
            : CadSectionImport.Derive(session, decisions, Token));
        Assert.Single(snapshot.Holes);
        var summary = snapshot.Summary;
        Assert.InRange(summary.TopologyRefinementBoundMeters, double.Epsilon, summary.ContourToleranceMeters);
        Assert.InRange(summary.TotalBoundMeters,
            Math.Max(summary.TopologyRefinementBoundMeters, summary.Stage5BoundMeters + summary.ConversionBoundMeters),
            summary.ContourToleranceMeters);
        var section = Handoff(snapshot);
        const double area = Math.PI * (10 * 5 - 9.999 * 4.999);
        Assert.True(section.Area.SquareMillimeters > 0);
        Assert.InRange(section.Area.SquareMillimeters, area * .95, area * 1.05);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ApproximationConvergesAgainstIndependentArea(bool spline)
    {
        var doc = new CadPlacementDocument();
        double area;
        if (spline)
        {
            doc.Add(doc.Model, CadSplineEvaluationTests.Raw(2,
                [new(0, 0, 0), new(.5, 2, 0), new(1, 0, 0)], [0, 0, 0, 1, 1, 1]));
            doc.Add(doc.Model, Line(1, 0, 0, 0));
            area = 2d / 3;
        }
        else
        {
            doc.Add(doc.Model, new RawEllipse(default, new(2, 0, 0), .5, 0, Math.Tau, Up, default));
            area = 2 * Math.PI;
        }

        var coarse = Import(doc, .02);
        var tight = Import(doc, .001);
        Assert.All(tight.Outer.Segments, s => Assert.Null(s.Arc));
        Assert.True(tight.Summary.Stage5BoundMeters <= coarse.Summary.Stage5BoundMeters);
        Assert.True(tight.Summary.TotalBoundMeters <= tight.Summary.ContourToleranceMeters);
        Assert.True(tight.Summary.ConversionBoundMeters > 0);
        var coarseProperties = Handoff(coarse).GeometryProperties;
        var tightProperties = Handoff(tight).GeometryProperties;
        double coarseError = Math.Abs(coarseProperties.Area.SquareMeters - area);
        double tightError = Math.Abs(tightProperties.Area.SquareMeters - area);
        Assert.InRange(tightError, 0, coarseError / 2);
        var inertia = spline ? (8d / 175, 1d / 30) : (Math.PI / 2, 2 * Math.PI);
        double coarseInertiaError = InertiaError(coarseProperties);
        double tightInertiaError = InertiaError(tightProperties);
        Assert.InRange(tightInertiaError, 0, coarseInertiaError / 2);
        output.WriteLine($"spline={spline}, stage5 coarse={coarse.Summary.Stage5BoundMeters:G6}, tight={tight.Summary.Stage5BoundMeters:G6}, " +
            $"area errors={coarseError:G6}/{tightError:G6}, max relative inertia errors={coarseInertiaError:G6}/{tightInertiaError:G6}");

        double InertiaError(SectionGeometryProperties p) => Math.Max(
            Math.Abs(p.Iy.MetersToTheFourth / inertia.Item1 - 1), Math.Abs(p.Iz.MetersToTheFourth / inertia.Item2 - 1));
    }

    [Fact]
    public void RationalSplineUsesVerifiedChordsAndHandsOffWithoutReordering()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, CadSplineEvaluationTests.Raw(2, [new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)],
            [0, 0, 0, 1, 1, 1], [1, Math.Sqrt(.5), 1]));
        doc.Add(doc.Model, Line(0, 1, 0, 0));
        doc.Add(doc.Model, Line(0, 0, 1, 0));
        var snapshot = Import(doc, .0005);
        Assert.True(snapshot.Summary.ApproximationSegmentCount > 1);
        Assert.InRange(Handoff(snapshot).Area.SquareMeters, Math.PI / 4 - .002, Math.PI / 4);
    }

    [Fact]
    public void ParametersAndScaleAreExplicitAndAnUnrepresentableToleranceBlocks()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 2, 2);
        var missing = CadSectionImport.Derive(CadImportSession.Create(doc.Build(), Token), Decisions(doc), Token);
        Assert.Contains(missing.Findings, f => f.Issue == CadSectionImportIssue.MissingParameters);
        Assert.Throws<ArgumentOutOfRangeException>(() => new CadImportParameters(double.NaN));
        var unconfirmed = CadSectionImport.Derive(Session(doc), new(doc.Model), Token);
        Assert.Null(unconfirmed.Snapshot);
        Assert.Contains(unconfirmed.Candidate!.Findings, f => f.Issue == CadCandidateIssue.ScaleConfirmationRequired);
        var underflow = CadSectionImport.Derive(Session(doc, double.Epsilon), Decisions(doc, 4), Token);
        Assert.Contains(underflow.Findings, f => f.Issue == CadSectionImportIssue.ToleranceUnrepresentable);
    }

    [Fact]
    public void UnsafeArcRoundoffDoesNotSnapToAnAnalyticCircle()
    {
        var doc = new CadPlacementDocument();
        Rectangle(doc, 0, 0, 4, 3);
        var circle = doc.Add(doc.Model, new RawCircle(new(1e14, 0, 0), 1.03, Up, 0));
        var result = CadSectionImport.Derive(Session(doc, 1e10), Decisions(doc) with { OuterBoundarySource = new(circle) }, Token);
        Assert.Equal(CadSourceTopologyStatus.Analyzed, result.Candidate!.Status);
        Assert.Null(result.Snapshot);
        Assert.Contains(result.Findings, f => f.Issue == CadSectionImportIssue.InsufficientPrecision);
    }

    [Fact]
    public void SharedBudgetAndCancellationAreAtomic()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawEllipse(default, new(2, 0, 0), .5, 0, Math.Tau, Up, default));
        var session = Session(doc, .0005);
        var decisions = Decisions(doc);
        var complete = SectionImportRun.Run(session, decisions, 256L << 20, Token);
        var snapshot = Verified(complete);
        // This allowance covers the conversion and snapshot slots alone, but is short of their
        // combined charge with the Stage-5 chords. Derive it independently of the final charge.
        long overlappingBudget = session.Placement.Charged + complete.Candidate!.Charged +
            860L * snapshot.Summary.ApproximationSegmentCount;
        var failure = SectionImportRun.Run(session, decisions, overlappingBudget, Token);
        Assert.Equal(CadSectionImportStatus.ResourceFailure, failure.Status);
        Assert.Null(failure.Snapshot);
        Assert.Null(failure.Candidate);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Equal(CadSectionImportStatus.Cancelled, CadSectionImport.Derive(session, decisions, cts.Token).Status);
    }

    [Fact]
    public void MeasuresLargerApproximatedProfileThroughCore()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawEllipse(default, new(10, 0, 0), .4, 0, Math.Tau, Up, default));
        var session = Session(doc, .0001);
        var decisions = Decisions(doc);
        var watch = Stopwatch.StartNew();
        var result = CadSectionImport.Derive(session, decisions, Token);
        var snapshot = Verified(result);
        var importTime = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        var section = Handoff(snapshot);
        output.WriteLine($"stage5={snapshot.Summary.ApproximationSegmentCount} final={snapshot.Outer.Segments.Length} " +
            $"charge={result.EstimatedChargedBytes} import_ms={importTime:F1} core_ms={watch.Elapsed.TotalMilliseconds:F1}");
        Assert.True(snapshot.Summary.ApproximationSegmentCount >= 256);
        Assert.InRange(section.Area.SquareMeters, 40 * Math.PI - .01, 40 * Math.PI);
    }

    private sealed class ImportPhases : IProgress<CadImportPhase>
    {
        public List<CadImportPhase> Items { get; } = [];
        public void Report(CadImportPhase value) => Items.Add(value);
    }

    private static CadImportSession Session(CadPlacementDocument doc, double tolerance = .001) =>
        CadImportSession.Create(doc.Build(), new CadImportParameters(tolerance), Token);
    private static CadImportDecisions Decisions(CadPlacementDocument doc, double scale = 1) =>
        new(doc.Model) { Scale = new(doc.Model, scale) };
    private static CadSectionSnapshot Import(CadPlacementDocument doc, double tolerance = .001) =>
        Verified(CadSectionImport.Derive(Session(doc, tolerance), Decisions(doc), Token));
    private static CadSectionSnapshot Verified(CadSectionImportResult result)
    {
        Assert.True(result.Status == CadSectionImportStatus.Verified,
            $"{result.Status}: {string.Join(", ", result.Findings.Select(f => f.Issue))}; " +
            $"candidate: {string.Join(", ", result.Candidate?.Findings.Select(f => f.Issue) ?? [])}; " +
            $"curve: {string.Join(", ", result.CurveDiagnostics.Select(f => f.Issue))}");
        return Assert.IsType<CadSectionSnapshot>(result.Snapshot);
    }

    private static ContourSectionDefinition Handoff(CadSectionSnapshot snapshot) =>
        SpanDraft.Engineering.CadSectionMeasurement.ValidateAndMeasure(snapshot);

    private static void Near(double expected, double actual) => Assert.InRange(actual, expected - 2e-11, expected + 2e-11);

    private static RawEntityId AddLine(CadPlacementDocument doc, PlacedPoint a, PlacedPoint b) =>
        doc.Add(doc.Model, Line(a.X, a.Y, b.X, b.Y, a.Z, b.Z));

    private static RawEntityId Rectangle(CadPlacementDocument doc, double x, double y, double w, double h)
    {
        var a = doc.Add(doc.Model, Line(x, y, x + w, y));
        doc.Add(doc.Model, Line(x + w, y, x + w, y + h));
        doc.Add(doc.Model, Line(x + w, y + h, x, y + h));
        doc.Add(doc.Model, Line(x, y + h, x, y));
        return a;
    }

    private static RawSpline Fit() => CadSplineEvaluationTests.Raw(3, [], []) with
    {
        FitPoints = [new(5, 0, 0), new(6, 3, 0), new(8, 1, 0), new(9, 0, 0)],
        KnotParameterization = RawField<int>.Stored(0),
        AdditionalFlags = RawField<int>.Stored(9),
    };

    private static RawVertex Vertex(double x, double y) => new(new(x, y, 0), null, 0, default,
        RawField<double>.Stored(0), default, default, default);
}
