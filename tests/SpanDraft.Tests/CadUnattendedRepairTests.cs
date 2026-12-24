using System.Collections.Immutable;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

/// <summary>Which connections the preparation joins without asking, and what it leaves to the user. Lengths are in mm.</summary>
public sealed class CadUnattendedRepairTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void RoundedJointsOfManyContoursAreRepairedInOneRunWithoutADecision()
    {
        // A plate 60 x 60 with corner radii of 5 and five holes, each circle divided into quarters. Every arc end is off by
        // a rounding of 1e-9, as in a drawing whose lines and arcs are exported separately.
        const double off = 1e-9;
        var doc = new CadPlacementDocument();
        Add(doc, (5, 0, 55, 0), (60, 5, 60, 55), (55, 60, 5, 60), (0, 55, 0, 5));
        foreach (var (x, y, turn) in new[] { (55, 5, 3), (55, 55, 0), (5, 55, 1), (5, 5, 2) })
            Quarter(x + off, y - off, 5, turn);
        foreach (var (x, y) in new[] { (30, 30), (15, 15), (45, 15), (45, 45), (15, 45) })
        for (int i = 0; i < 4; i++)
            Quarter(x + (i % 2 == 0 ? off : 0), y, 4, i);

        var phases = new List<CadImportPhase>();
        var section = Import(doc, progress: new Phases(phases));
        Verified(section);
        Assert.Equal(5, section.Geometry.Snapshot!.Holes.Length);
        Assert.Equal(3600 - (100 - 25 * Math.PI) - 5 * 16 * Math.PI, section.Section!.Area.SquareMillimeters, 6);
        Assert.Equal(24, section.Geometry.Snapshot.Holes.Prepend(section.Geometry.Snapshot.Outer).Sum(r => r.Segments.Count(s => s.Arc.HasValue)));
        Assert.Equal(28, section.Geometry.Candidate!.AppliedConnections.Length);
        Assert.InRange(section.Geometry.Snapshot.Summary.RepairBoundMeters, 1e-12, 1e-11);
        Assert.Single(phases, CadImportPhase.Connections);
        Assert.Single(phases, CadImportPhase.Conversion);

        void Quarter(double x, double y, double radius, int turn) => doc.Add(doc.Model,
            new RawArc(new(x, y, 0), radius, new(turn * Math.PI / 2), new((turn + 1) * Math.PI / 2), new(0, 0, 1), 0));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.02)]
    [InlineData(0.005)]
    public void AClosedThinWalledContourNeedsNoRepairWhateverToleranceIsSet(double wall)
    {
        var expected = Channel(wall, faces: true);
        foreach (var (connection, contour) in new[] { (.0001, .01), (2d, 5d) })
        {
            var section = Import(expected, connection, contour);
            Verified(section);
            Assert.Null(section.Geometry.Candidate!.Preparation);
            Assert.Empty(section.Geometry.Candidate.OpenEnds);
            Assert.Equal(100 * wall - 2 * wall * wall, section.Section!.Area.SquareMillimeters, 9);
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.2)]
    [InlineData(0.02)]
    public void ARaisedToleranceDoesNotRemoveTheEndFacesOfAWallUnnoticed(double wall)
    {
        // The end faces of a channel are missing. Joining the ends makes both legs run out to a point, a different section.
        var doc = Channel(wall, faces: false);
        var narrow = Import(doc);
        Assert.Null(narrow.Section);
        Assert.False(narrow.Geometry.Candidate!.DecisionPending);
        Assert.All(narrow.Geometry.Candidate.OpenEnds, end =>
        {
            Assert.Equal(CadOpenEndReason.NoPartner, end.Reason);
            Assert.Equal(wall / 1000, end.NearestDistanceMeters!.Value, 15);
        });

        var session = Session(doc, 5);
        var limits = new CadPreparationTolerances(.002, 1e-7);
        var pending = CadSectionMeasurement.ImportAutomatic(session, All(session), Millimeters, limits, cancellationToken: Token);
        Assert.Null(pending.Section);
        Assert.Equal(CadSectionImportStatus.DecisionRequired, pending.Status);
        Assert.Equal(CadSectionImportIssue.PreparationApprovalRequired, Assert.Single(pending.Geometry.Findings).Issue);
        var candidate = pending.Geometry.Candidate!;
        Assert.True(candidate.DecisionPending);
        Assert.Empty(candidate.AppliedConnections);
        Assert.Equal(4, candidate.OpenEnds.Length);
        Assert.All(candidate.OpenEnds, end => Assert.Equal(CadOpenEndReason.DecisionRequired, end.Reason));
        var plan = candidate.Preparation!;
        Assert.Equal([0, 1], plan.DecisionRequired.Order());

        // Only the explicit decision applies them, and this is what it changes: 40 mm wide, 30 mm high, legs of half the area.
        var approved = CadSectionMeasurement.ImportAutomatic(session, All(session), Millimeters, limits, new(plan, [0, 1]), cancellationToken: Token);
        Verified(approved);
        Assert.Equal(100 * wall - 2 * wall * wall - wall * (30 - wall), approved.Section!.Area.SquareMillimeters, 9);
    }

    [Theory]
    [InlineData(.0099, true)]
    [InlineData(.0101, false)]
    public void TheUnattendedLimitDoesNotFollowTheConnectionTolerance(double gap, bool applied)
    {
        var section = Import(Square(gap), connection: .05, contour: .1);
        Assert.Equal(applied, section.Section is not null);
        Assert.Equal(applied ? 1 : 0, section.Geometry.Candidate!.AppliedConnections.Length);
        Assert.Equal(!applied, section.Geometry.Candidate.DecisionPending);
    }

    [Theory]
    [InlineData(.6, true)]
    [InlineData(.9, false)]
    public void ARefittedArcStaysWithinTheUnattendedLimitInEveryPoint(double share, bool analytic)
    {
        // Both ends of an arc of 200 degrees move outwards, so its middle moves by 1.55 times as much.
        const double r = 20, sweep = 200 * Math.PI / 180, first = (Math.PI - sweep) / 2, last = first + sweep;
        double limit = CadPreparationTolerances.UnattendedRepairMeters * 1000;
        var (start, end) = (Off(first, Math.PI / 2 - sweep / 4), Off(last, Math.PI / 2 + sweep / 4));
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawArc(new(start.X, start.Y - 3, 0), 3, new(0), new(Math.PI / 2), new(0, 0, 1), 0));
        doc.Add(doc.Model, new RawArc(new(end.X, end.Y - 3, 0), 3, new(Math.PI / 2), new(Math.PI), new(0, 0, 1), 0));
        var arc = doc.Add(doc.Model, new RawArc(default, r, new(first), new(last), new(0, 0, 1), 0));
        Add(doc, (end.X - 3, end.Y - 3, end.X - 3, -30), (end.X - 3, -30, start.X + 3, -30), (start.X + 3, -30, start.X + 3, start.Y - 3));
        // The connection tolerance alone would allow the refitted arc in both cases.
        var section = Import(doc, connection: .05, contour: .1);
        Verified(section);
        Assert.All(section.Geometry.Candidate!.AppliedConnections, connection => Assert.True(connection.Unattended));
        Assert.Equal(analytic, section.Geometry.Snapshot!.Outer.Segments.Any(s => s.Source == new ImportEntityId(arc) && s.Arc.HasValue));
        Assert.InRange(section.Geometry.Snapshot.Summary.RepairBoundMeters, 0, limit / 1000);

        (double X, double Y) Off(double angle, double turn) => (r * Math.Cos(angle) + share * limit * Math.Cos(turn),
            r * Math.Sin(angle) + share * limit * Math.Sin(turn));
    }

    [Fact]
    public void AGapBeyondTheToleranceStaysOpenAndStatesItsWidth()
    {
        var section = Import(Square(.05));
        Assert.Null(section.Section);
        Assert.Equal(CadSectionImportIssue.CandidateUnresolved, Assert.Single(section.Geometry.Findings).Issue);
        Assert.Null(section.Geometry.Candidate!.Preparation);
        Assert.Equal(.0001 / 1000, section.Geometry.Candidate.ConnectionProposals!.ToleranceMeters);
        var ends = section.Geometry.Candidate.OpenEnds;
        Assert.Equal(2, ends.Length);
        Assert.Equal(ends[1].Endpoint, ends[0].Nearest);
        Assert.Equal(ends[0].Endpoint, ends[1].Nearest);
        Assert.All(ends, end => Assert.Equal((CadOpenEndReason.NoPartner, 5e-5), (end.Reason, Math.Round(end.NearestDistanceMeters!.Value, 12))));
    }

    [Fact]
    public void AnAmbiguousEndStaysOpenWhileTheUnambiguousOnesAreJoined()
    {
        // The left side ends short of the first corner, where a second free end lies equally close. The corner on the right
        // has an ordinary small gap.
        var doc = new CadPlacementDocument();
        Add(doc, (0, 0, 40, 0), (40, .00005, 40, 30), (40, 30, 0, 30), (0, 30, 0, .00005), (-.00005, 0, -10, -10));
        var section = Import(doc);
        Assert.Null(section.Section);
        var candidate = section.Geometry.Candidate!;
        var joined = Assert.Single(candidate.AppliedConnections);
        Assert.Equal(new PlacedPoint(40, 0, 0), joined.FirstOriginal);
        Assert.Equal(new PlacedPoint(40, .00005, 0), joined.SecondOriginal);
        Assert.Equal(3, candidate.OpenEnds.Count(end => end.Reason == CadOpenEndReason.SeveralPartners));
        Assert.Equal(CadOpenEndReason.NoPartner, Assert.Single(candidate.OpenEnds, end => end.Point.X == -10).Reason);
        Assert.False(candidate.DecisionPending);
    }

    [Fact]
    public void ADecisionOnLargeRepairsIsOnlyAskedForIfItClosesTheContours()
    {
        // A gap of 0.02 needs a decision, but a second gap of 1 is beyond the tolerance: the decision would change nothing.
        var doc = new CadPlacementDocument();
        Add(doc, (0, 0, 40, 0), (40, .02, 40, 30), (40, 30, 0, 30), (0, 30, 0, 1));
        var candidate = Import(doc, connection: .05, contour: .1).Geometry.Candidate!;
        Assert.Single(candidate.Preparation!.DecisionRequired);
        Assert.False(candidate.DecisionPending);
        Assert.Equal(new[] { CadOpenEndReason.NoPartner, CadOpenEndReason.NoPartner, CadOpenEndReason.DecisionRequired, CadOpenEndReason.DecisionRequired },
            candidate.OpenEnds.Select(end => end.Reason).Order());
    }

    [Fact]
    public void AnAlmostClosedArcIsNotJoinedWithItself()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawArc(default, 20, new(0), new(Math.Tau - 1e-6), new(0, 0, 1), 0));
        var section = Import(doc);
        Assert.Null(section.Section);
        Assert.Equal(new[] { CadOpenEndReason.ElementWouldCollapse, CadOpenEndReason.ElementWouldCollapse },
            section.Geometry.Candidate!.OpenEnds.Select(end => end.Reason));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.00005)]
    public void CrossingContoursNameBothElementsWithAndWithoutARepair(double gap)
    {
        var doc = Square(gap);
        var hole = doc.Add(doc.Model, new RawCircle(new(40, 15, 0), 5, new(0, 0, 1), 0));
        var section = Import(doc);
        Assert.Equal(CadSectionImportStatus.Blocked, section.Status);
        Assert.Null(section.Section);
        var finding = Assert.Single(section.Geometry.Findings);
        Assert.Equal(CadSectionImportIssue.BoundaryRelationshipUnproved, finding.Issue);
        Assert.Equal(new[] { new RawEntityId(2), hole }.ToHashSet(), new[] { finding.Subject!.Value.Entity, finding.Other!.Value.Entity }.ToHashSet());
        Assert.Equal(gap > 0 ? 1 : 0, section.Geometry.Candidate!.AppliedConnections.Length);
    }

    private static CadPlacementDocument Square(double gap)
    {
        var doc = new CadPlacementDocument();
        Add(doc, (0, 0, 40, 0), (40, 0, 40, 30), (40, 30, 0, 30), (0, 30, 0, gap));
        return doc;
    }

    // 40 wide, 30 high, open at the top.
    private static CadPlacementDocument Channel(double wall, bool faces)
    {
        var doc = new CadPlacementDocument();
        Add(doc, (0, 30, 0, 0), (0, 0, 40, 0), (40, 0, 40, 30), (40 - wall, 30, 40 - wall, wall), (40 - wall, wall, wall, wall), (wall, wall, wall, 30));
        if (faces)
            Add(doc, (0, 30, wall, 30), (40, 30, 40 - wall, 30));
        return doc;
    }

    private static void Add(CadPlacementDocument doc, params (double X1, double Y1, double X2, double Y2)[] lines)
    {
        foreach (var (x1, y1, x2, y2) in lines)
            doc.Add(doc.Model, Line(x1, y1, x2, y2));
    }

    private static readonly CadDrawingScale Millimeters = new(CadDrawingUnit.Millimeter, 1, 1);

    private static CadImportSession Session(CadPlacementDocument doc, double contour) =>
        CadImportSession.Create(doc.Build(), new CadImportParameters(contour / 1000), Token);

    private static CadImportDecisions All(CadImportSession session) => new()
    {
        Revision = session.Revision, SelectedElements = session.Placement.Entities.Select(entity => entity.Id).ToImmutableHashSet(),
    };

    private static CadMeasuredSection Import(CadPlacementDocument doc, double connection = .0001, double contour = .01, IProgress<CadImportPhase>? progress = null)
    {
        var session = Session(doc, contour);
        return CadSectionMeasurement.ImportAutomatic(session, All(session), Millimeters, new(connection / 1000, 1e-7), progress: progress, cancellationToken: Token);
    }

    private static void Verified(CadMeasuredSection section) => Assert.True(section.Status == CadSectionImportStatus.Verified && section.Section is not null,
        section.CoreRefusal ?? string.Join(", ", section.Geometry.Findings) + string.Join(", ", section.Geometry.Candidate?.Findings ?? []));

    private sealed class Phases(List<CadImportPhase> items) : IProgress<CadImportPhase>
    {
        public void Report(CadImportPhase value) => items.Add(value);
    }
}
