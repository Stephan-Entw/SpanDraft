using System.Collections.Immutable;
using System.Diagnostics;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Import;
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
        Assert.Equal(snapshot.Summary.ContourToleranceMeters, section.ImportTolerance!.Value.Meters);
        Assert.Contains(section.Axes, a => a.AxisDesignation == SectionAxisDesignation.Y);
        Near(1d / 3, section.GetAxis(SectionAxisDesignation.Y).PositiveSectionModulus.CubicMeters);
        var quarter = section.Rotated(90);
        Near(props.Iy.MetersToTheFourth, quarter.GeometryProperties.Iz.MetersToTheFourth);
        var free = section.Rotated(21);
        Assert.Contains(free.Axes, a => a.AxisDesignation == SectionAxisDesignation.U);
        Assert.Throws<KeyNotFoundException>(() => free.GetAxis(SectionAxisDesignation.Y));
        Near(free.Area.SquareMeters, free.MirroredAboutY().MirroredAboutZ().Area.SquareMeters);
        var line = Assert.IsType<SectionLine>(section.Geometry.OuterContour.Segments[0]);
        Assert.Equal(2, section.WithVerticalEdge(line).Area.SquareMeters);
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
        var result = CadSectionImport.Derive(Session(doc), Decisions(doc), Token);
        Assert.Null(result.Snapshot);
        Assert.Contains(result.Findings, f => f.Issue == CadSectionImportIssue.InvalidBoundary);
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

    [Fact]
    public void ThinEllipticalWallRefinesOnlyConflictingHullsAndKeepsItsHole()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawEllipse(default, new(10, 0, 0), .5, 0, Math.Tau, Up, default));
        doc.Add(doc.Model, new RawEllipse(default, new(9.999, 0, 0), 4.999 / 9.999, 0, Math.Tau, Up, default));
        var session = Session(doc, .00001);
        var decisions = Decisions(doc, .001);
        var snapshot = Verified(CadSectionImport.Derive(session, decisions, Token));
        Assert.Single(snapshot.Holes);
        Assert.InRange(snapshot.Summary.TopologyRefinementBoundMeters, double.Epsilon, snapshot.Summary.ContourToleranceMeters);
        Assert.True(snapshot.Summary.TotalBoundMeters <= snapshot.Summary.ContourToleranceMeters);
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
