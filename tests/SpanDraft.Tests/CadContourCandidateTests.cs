using System.Collections.Immutable;

using SpanDraft.Import;
using SpanDraft.Import.Topology;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed class CadContourCandidateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void DirectedRingUsesIncidenceAndExplicitReversalInsteadOfMembershipOrder()
    {
        var doc = new CadPlacementDocument();
        var a = Add(doc, Line(0, 0, 2, 0));
        var b = Add(doc, Line(2, 2, 2, 0));
        var c = Add(doc, Line(2, 2, 0, 2));
        var d = Add(doc, Line(0, 2, 0, 0));
        var result = Derive(Session(doc));
        var members = Assert.Single(result.Source!.Components).Members;
        Assert.Equal(new[] { a, d, b, c }, members);
        var chain = Assert.Single(result.Chains);
        Assert.Equal(CadSourceComponentKind.ClosedCycle, chain.Kind);
        Assert.Equal(new[] { new CadChainStep(a, null, false), new(b, null, true),
            new(c, null, false), new(d, null, false) }, chain.Steps.ToArray());
        Assert.Empty(result.Normalizations);
    }

    [Fact]
    public void AnchoredCropRejectsSeparatedPlaneEvenWithOverlappingFootprint()
    {
        var doc = new CadPlacementDocument();
        var (a, b) = Ring(doc, 5);
        var foreign = Add(doc, Line(.25, .25, 1, 1, 6, 6));
        var session = Session(doc);
        Assert.Equal(CadPlaneStatus.NotCoplanar, Derive(session).Plane!.Status);
        var result = Derive(session, new() { Crop = Crop(doc, a, b) });
        Assert.Equal(CadCropRelation.Outside, Element(result, foreign).Crop);
        Assert.Equal(CadPlaneStatus.Projected, result.CropPlane!.Status);
        Assert.Equal(CadPlaneStatus.Projected, result.Plane!.Status);
        Assert.Equal(5, result.Plane.Frame!.Origin.Z);
        Assert.Equal(4, Assert.Single(result.Chains).Steps.Length);
    }

    [Fact]
    public void CropSeparatesWholeLinesAndConicsAndKeepsUnknownSourcesUnresolved()
    {
        var doc = new CadPlacementDocument();
        var (a, b) = Ring(doc);
        var inside = Add(doc, Line(.25, .25, 1, 1));
        var outside = Add(doc, Line(3, 0, 4, 0));
        var crossing = Add(doc, Line(-1, .5, 3, .5));
        var insideCircle = Add(doc, new RawCircle(new(1, 1, 0), .25, new(0, 0, 1), 0));
        var outsideCircle = Add(doc, new RawCircle(new(4, 1, 0), .25, new(0, 0, 1), 0));
        var crossingCircle = Add(doc, new RawArc(new(1, .5, 0), 1.75, new(0), new(Math.PI), new(0, 0, 1), 0));
        var unknown = Add(doc, new RawUnsupported("REGION"), RawSupport.Unsupported);
        var session = Session(doc);
        var decisions = new CadImportDecisions { Crop = Crop(doc, a, b) };
        var result = Derive(session, decisions);
        Assert.Equal(CadCropRelation.Inside, Element(result, inside).Crop);
        Assert.Equal(CadCropRelation.Outside, Element(result, outside).Crop);
        Assert.Equal(CadCropRelation.Straddling, Element(result, crossing).Crop);
        Assert.Equal(CadCropRelation.Inside, Element(result, insideCircle).Crop);
        Assert.Equal(CadCropRelation.Outside, Element(result, outsideCircle).Crop);
        Assert.Equal(CadCropRelation.Straddling, Element(result, crossingCircle).Crop);
        Assert.Equal(CadCropRelation.Unknown, Element(result, unknown).Crop);
        Assert.Equal(CadSourceTopologyStatus.Blocked, result.Status);

        var kept = Derive(session, decisions with
        {
            CropBoundary = decisions.CropBoundary.Add(crossing, CadClassificationDecision.Include),
        });
        Assert.Equal(CadCandidateSelection.Selected, Element(kept, crossing).Selection);
        Assert.Equal(new[] { new PlacedPoint(-1, .5, 0), new(3, .5, 0) },
            kept.Nodes.Where(n => n.Endpoints.Any(e => e.Segment == crossing)).Select(n => n.Point));
    }

    [Fact]
    public void ArcWithBothEndsInsideCanLeaveTheRectangle()
    {
        var doc = new CadPlacementDocument();
        var (a, b) = Ring(doc);
        var arc = Add(doc, new RawArc(new(1, 1.75, 0), .75, new(0), new(Math.PI), new(0, 0, 1), 0));
        var result = Derive(Session(doc), new() { Crop = Crop(doc, a, b) });
        Assert.Equal(CadCropRelation.Straddling, Element(result, arc).Crop);
        Assert.Contains(result.Findings, f => f.Issue == CadCandidateIssue.CropBoundaryRequired && f.Subject == arc);
    }

    [Fact]
    public void CropProvesSplineHullAndUsesTheAnchoredTiltedPlane()
    {
        var doc = new CadPlacementDocument();
        var a = Add(doc, Line(0, 0, 2, 0, 5, 5));
        var b = Add(doc, Line(2, 0, 2, 2, 5, 7));
        var inside = Add(doc, Spline([new(.5, .25, 5.25), new(1, .5, 5.5), new(1.5, 1, 6)], [1, 2, 1]));
        var outside = Add(doc, Spline([new(.5, .25, 5.5), new(1, .5, 5.75), new(1.5, 1, 6.25)], [1, 2, 1]));
        var box = Crop(doc, a, b) with { Minimum = new(-5, -5), Maximum = new(5, 5) };
        var result = Derive(Session(doc), new() { Crop = box });
        Assert.Equal(CadPlaneStatus.Projected, result.Plane!.Status);
        Assert.NotEqual(0, result.CropPlane!.Frame!.Normal.Y);
        Assert.Equal(CadCropRelation.Inside, Element(result, inside).Crop);
        Assert.Equal(CadCropRelation.Outside, Element(result, outside).Crop);
    }

    [Fact]
    public void CollinearOrStaleCropAnchorsCannotInventAProjection()
    {
        var doc = new CadPlacementDocument();
        var (a, b) = Ring(doc);
        var crop = Crop(doc, a, b);
        var session = Session(doc);
        var collinear = Derive(session, new() { Crop = crop with { Third = crop.First } });
        Assert.Null(collinear.CropPlane!.Frame);
        Assert.Empty(collinear.Nodes);
        var stale = Derive(session, new() { Crop = crop with { Third = new(new(new(99)), CadCropPointRole.End) } });
        Assert.Contains(stale.Findings, f => f.Issue == CadCandidateIssue.StaleCropAnchor);
        Assert.Empty(stale.Nodes);
    }

    [Theory]
    [InlineData(false, CadPlaneStatus.Projected)]
    [InlineData(true, CadPlaneStatus.NotCoplanar)]
    public void AnalyticAndSplineWitnessesMustPassTheSameTiltedPlane(bool separated, CadPlaneStatus expected)
    {
        var doc = new CadPlacementDocument();
        var def = doc.Block();
        doc.Add(def, Line(0, 0, 2, 0));
        doc.Add(def, Arc(default, new(0, -1, 1)));
        double shift = separated ? .25 : 0;
        doc.Add(def, Spline([new(0, 0, shift), new(1, 2, 2 + shift), new(2, 2, 2 + shift)]));
        doc.Add(doc.Model, Insert(def, new(0, 0, 5)));
        var raw = doc.Build();
        var result = Derive(CadImportSession.Create(raw, Token));
        Assert.Equal(expected, result.Plane!.Status);
        if (!separated)
        {
            var reverse = raw with
            {
                Blocks = raw.Blocks.Select(b => b.Id == def ? b with
                    { Entities = b.Entities.Reverse().ToImmutableArray() } : b).ToImmutableArray(),
            };
            Assert.Equal(result.Plane.Frame, Derive(CadImportSession.Create(reverse, Token)).Plane!.Frame);
        }
    }

    [Fact]
    public void IncludingAWholeOffPlaneCrossingDoesNotProjectAwayItsDepth()
    {
        var doc = new CadPlacementDocument();
        var (a, b) = Ring(doc);
        var crossing = Add(doc, Line(.25, .25, 1, 1, -1, 1));
        var decisions = new CadImportDecisions { Crop = Crop(doc, a, b) };
        var session = Session(doc);
        Assert.Equal(CadCropRelation.Straddling, Element(Derive(session, decisions), crossing).Crop);
        var result = Derive(session, decisions with
        {
            CropBoundary = decisions.CropBoundary.Add(crossing, CadClassificationDecision.Include),
        });
        Assert.Equal(CadCandidateSelection.Selected, Element(result, crossing).Selection);
        Assert.Equal(CadPlaneStatus.NotCoplanar, result.Plane!.Status);
    }

    [Fact]
    public void ExcessivePlacementRoundoffWithholdsTheJointPlane()
    {
        var doc = new CadPlacementDocument();
        var definition = doc.Block();
        doc.Add(definition, new RawCircle(default, 1, new(0, 0, 1), 0));
        Add(doc, Insert(definition, new(1e15, 1e15, 0), rotation: .7));
        var result = Derive(Session(doc));
        Assert.Equal(CadPlaneStatus.InsufficientPrecision, result.Plane!.Status);
        Assert.Null(result.Plane.Frame);
    }

    [Fact]
    public void RoomSelectionNeverMixesDrawingSpaces()
    {
        var doc = new CadPlacementDocument();
        Ring(doc);
        var paper = doc.Block(RawBlockKind.PaperSpace);
        var other = new ImportEntityId(doc.Add(paper, Line(0, 0, 2, 0)));
        var session = Session(doc);
        Assert.Null(Derive(session).Plane);
        var result = Derive(session, new(doc.Model));
        Assert.Equal(CadPlaneStatus.Projected, result.Plane!.Status);
        Assert.DoesNotContain(result.Elements, e => e.Id == other);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnerPointProofOnlyNormalizesAUniqueArcJoin(bool ambiguous)
    {
        var doc = new CadPlacementDocument();
        var definition = doc.Block();
        var arc = doc.Add(definition, new RawArc(new(-2, 0, 0), 2, new(0), new(1), new(0, 0, 1), 0));
        var line = doc.Add(definition, Line(0, 0, 1, 0));
        if (ambiguous)
            doc.Add(definition, Line(0, 0, 0, -1));
        var insert = doc.Add(doc.Model, Insert(definition, new(Math.ScaleB(1, -54), 0, 0)));
        var session = Session(doc);
        var result = Derive(session);
        var a = End(new(arc, [new(insert, 0, 0)]), start: true);
        var b = End(new(line, [new(insert, 0, 0)]), start: true);
        var arcGeometry = Assert.IsType<PlacedConic>(Assert.Single(session.Placement.Curves, c => c.Id == a.Segment));
        Assert.Equal(new PlacedPoint(0, 0, 0), arcGeometry.Start);
        if (ambiguous)
        {
            Assert.Empty(result.Normalizations);
            Assert.Contains(result.Findings, f => f.Issue == CadCandidateIssue.NormalizationAmbiguous);
        }
        else
        {
            var proof = Assert.Single(result.Normalizations);
            Assert.Equal((b, a), (proof.First, proof.Second));
            Assert.Equal(arcGeometry.Start, proof.Shared);
            Assert.Equal(new PlacedPoint(Math.ScaleB(1, -54), 0, 0), proof.FirstOriginal);
            Assert.Equal(Math.ScaleB(1, -54), proof.FirstDisplacementBound);
            Assert.Equal(2, arcGeometry.CircleRadius);
            Assert.Equal(1, arcGeometry.Sweep);
            Assert.Equal(2, Assert.Single(result.Nodes, n => n.Point == proof.Shared).Endpoints.Length);
        }
    }

    [Fact]
    public void OneBitAndOutOfPlaneGapsAreStillDistinct()
    {
        var doc = new CadPlacementDocument();
        Add(doc, Line(0, 0, 1, 0));
        Add(doc, Line(Math.BitIncrement(1), 0, 2, 0));
        Add(doc, Line(2, 0, 2, 1, double.Epsilon, double.Epsilon));
        Add(doc, Line(0, 0, 0, 1));
        var result = Derive(Session(doc));
        Assert.Empty(result.Normalizations);
        Assert.Equal(3, result.Chains.Length);
        Assert.NotEqual(CadPlaneStatus.Projected, result.Plane!.Status);
    }

    [Fact]
    public void CommonOwnerPointDoesNotAuthorizeChangingAnUnprovedStoredCircle()
    {
        var doc = new CadPlacementDocument();
        var definition = doc.Block();
        doc.Add(definition, new RawArc(new(-2, 0, 0), 2, new(0), new(1), new(0, 0, 1), 0));
        doc.Add(definition, Line(0, 0, 1, 0));
        Add(doc, Insert(definition, new(Math.ScaleB(1, -54), 0, 0), rotation: .3));
        var session = Session(doc);
        var conic = Assert.IsType<PlacedConic>(session.Placement.Curves[0]);
        Assert.NotEqual(conic.Start, Assert.IsType<PlacedLine>(session.Placement.Curves[1]).Start);
        var result = Derive(session);
        Assert.Empty(result.Normalizations);
        Assert.Equal(2, result.Chains.Length);
    }

    [Fact]
    public void ProximityChainsDoNotCreateTransitiveEndpointGroups()
    {
        var doc = new CadPlacementDocument();
        double middle = Math.BitIncrement(1);
        Add(doc, Line(1, 0, 1, 1));
        Add(doc, Line(middle, 0, middle, -1));
        Add(doc, Line(Math.BitIncrement(middle), 0, 2, 0));
        var result = Derive(Session(doc));
        Assert.Empty(result.Normalizations);
        Assert.Equal(3, result.Chains.Length);
        Assert.Equal(6, result.Nodes.Length);
    }

    [Fact]
    public void DecimalArcDigitsCannotAuthorizeNormalization()
    {
        const string arc = "0\nARC\n8\n0\n10\n0\n20\n0\n30\n0\n40\n10\n50\n0\n51\n45.0\n";
        // An independently constructed adjacent point is close, but not the stored-angle endpoint.
        var text = CadImportTestDrawing.Legacy(arc + CadImportTestDrawing.Line(7.07107, 7.07106, 3, 8));
        var raw = Assert.IsType<RawCadDocument>(CadImportTestDrawing.Read(text).Document);
        var result = Derive(CadImportSession.Create(raw, Token));
        Assert.Empty(result.Normalizations);
        Assert.Equal(2, result.Chains.Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MergeKeepsTheExplicitTargetAndNeverAverages(bool reverse)
    {
        var doc = new CadPlacementDocument();
        var a = End(Add(doc, Line(0, 0, 1, 0)));
        var b = End(Add(doc, Line(1.5, 0, 2, 1)), start: true);
        var intent = reverse ? new CadEndpointMerge(b, a) : new(a, b);
        var result = Derive(Session(doc), new() { Merges = [intent] });
        var merge = Assert.Single(result.Merges);
        Assert.Equal(intent, merge.Decision);
        Assert.Equal(reverse ? new PlacedPoint(1, 0, 0) : new(1.5, 0, 0), merge.Target);
        Assert.Equal(2, Assert.Single(result.Nodes, n => n.Point == merge.Target).Endpoints.Length);
        Assert.Empty(result.Normalizations);
    }

    [Fact]
    public void ArcMergeRequiresUnchangedCircleAndRepairsAreAtomic()
    {
        var doc = new CadPlacementDocument();
        var arc = End(Add(doc, Arc(default, new(0, 0, 1))), start: true);
        var offCircle = End(Add(doc, Line(3, 0, 4, 1)), start: true);
        var target = End(Add(doc, Line(0, -1, 0, -2)), start: true);
        var session = Session(doc);
        var valid = Derive(session, new() { Merges = [new(arc, target)] });
        Assert.Single(valid.Merges);
        var invalid = Derive(session, new() { Merges = [new(arc, offCircle), new(target, offCircle)] });
        Assert.Empty(invalid.Merges);
        Assert.Contains(invalid.Findings, f => f.Issue == CadCandidateIssue.InvalidRepair);
    }

    [Fact]
    public void GapClosesWithoutMovingSourcesAndHasCanonicalIdentity()
    {
        var doc = new CadPlacementDocument();
        var a = End(Add(doc, Line(0, 0, 2, 0)), start: true);
        Add(doc, Line(2, 0, 2, 2));
        var b = End(Add(doc, Line(2, 2, 0, 2)));
        var session = Session(doc);
        var first = Derive(session, new() { GapCloses = [new(a, b)] });
        var reverse = Derive(session, new() { GapCloses = [new(b, a)] });
        var gap = Assert.Single(first.GapEdges);
        Assert.Equal(gap, Assert.Single(reverse.GapEdges));
        Assert.Equal(new PlacedPoint(0, 0, 0), gap.Start);
        Assert.Equal(new PlacedPoint(0, 2, 0), gap.End);
        Assert.Equal(CadSourceComponentKind.ClosedCycle, Assert.Single(first.Chains).Kind);
        Assert.Equal(gap.Id, Assert.Single(Assert.Single(first.Chains).Steps, s => s.Curve is null).Gap);
        var duplicate = Derive(session, new() { GapCloses = [new(a, b), new(b, a)] });
        Assert.Empty(duplicate.GapEdges);
        Assert.Contains(duplicate.Findings, f => f.Issue == CadCandidateIssue.ConflictingRepair);
    }

    [Fact]
    public void StaleExcludedOccupiedAndSelfRepairEndpointsAreRejected()
    {
        var doc = new CadPlacementDocument();
        var (a, _) = Ring(doc);
        var free = End(Add(doc, Line(3, 0, 4, 0)));
        var excluded = Add(doc, Line(5, 0, 6, 0));
        var decision = new CadImportDecisions();
        var result = Derive(Session(doc), decision with
        {
            Classification = decision.Classification.Add(excluded, CadClassificationDecision.Exclude),
            Merges = [new(free, End(excluded)), new(free, End(new(new(99))))],
            GapCloses = [new(free, free), new(free, End(a))],
        });
        Assert.Empty(result.GapEdges);
        Assert.Empty(result.Merges);
        Assert.Contains(result.Findings, f => f.Issue == CadCandidateIssue.EndpointOutsideSelection);
        Assert.Contains(result.Findings, f => f.Issue == CadCandidateIssue.StaleEndpoint);
        Assert.Equal(2, result.Findings.Count(f => f.Issue == CadCandidateIssue.InvalidRepair));
    }

    [Fact]
    public void ScaleCandidatesPreserveEvidenceConflictsAndConfirmationIsExplicit()
    {
        var doc = new CadPlacementDocument();
        var (a, _) = Ring(doc);
        var first = Add(doc, Dimension(1));
        var second = Add(doc, Dimension(2));
        Add(doc, Dimension(3) with { TextOverride = RawField<string>.Stored("100") });
        Add(doc, Dimension(4) with { Kind = RawDimensionKind.AngularThreePoint });
        Add(doc, Dimension(5) with { StoredMeasurement = RawField<double>.Stored(99) });
        var raw = doc.Build();
        var session = CadImportSession.Create(raw with
        {
            Header = raw.Header with { InsertionUnits = RawField<int>.Stored(1) },
        }, Token);
        var reference = new CadReferenceMeasurement(End(a, true), End(a), .10);
        var result = Derive(session, new() { ReferenceMeasurement = reference });
        Assert.Equal(new[] { .05, .0254, .0508, .001 }, result.ScaleCandidates.Select(c => c.MetersPerDrawingUnit));
        Assert.Equal(new[] { first, second }, result.ScaleCandidates.SelectMany(c => c.Evidence)
            .Where(e => e.Kind == CadScaleEvidenceKind.AlignedDimension).Select(e => e.Subject!.Value));
        Assert.Contains(result.Findings, f => f.Issue == CadCandidateIssue.ConflictingScaleEvidence);
        Assert.Contains(result.Findings, f => f.Issue == CadCandidateIssue.ScaleConfirmationRequired);
        Assert.Null(result.ConfirmedMetersPerDrawingUnit);
        Assert.Equal(new PlaneCoordinate(.1, .1), result.ScaleCandidates[0].IndicativeExtentMeters);
        Assert.Equal(.02, Derive(session, new() { Scale = new(doc.Model, .02) }).ConfirmedMetersPerDrawingUnit);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(999, double.NaN)]
    [InlineData(0, double.PositiveInfinity)]
    public void UnknownUnitsAndInvalidScaleOnlyLeaveTheMillimeterProposal(int units, double invalid)
    {
        var doc = new CadPlacementDocument();
        var paper = doc.Block(RawBlockKind.PaperSpace);
        Ring(doc, space: paper);
        doc.Add(paper, Dimension(1));
        var raw = doc.Build();
        var session = CadImportSession.Create(raw with { Header = raw.Header with
            { InsertionUnits = RawField<int>.Stored(units) } }, Token);
        var result = Derive(session, new(paper) { Scale = new(paper, invalid) });
        Assert.Null(result.ConfirmedMetersPerDrawingUnit);
        Assert.Equal(CadScaleEvidenceKind.MillimeterFallback, Assert.Single(Assert.Single(result.ScaleCandidates).Evidence).Kind);
        Assert.Contains(result.Findings, f => f.Issue == CadCandidateIssue.InvalidScale);
        Assert.Contains(Derive(session, new(paper) { Scale = new(doc.Model, .01) }).Findings,
            f => f.Issue == CadCandidateIssue.StaleScale);
    }

    [Fact]
    public void IdenticalInputsAndReorderedDecisionMapsYieldIdenticalResultStructure()
    {
        var doc = new CadPlacementDocument();
        var (a, b) = Ring(doc);
        var session = Session(doc);
        var initial = new CadImportDecisions { Scale = new(doc.Model, .001), Crop = Crop(doc, a, b) };
        var x = Derive(session, initial with { Classification = initial.Classification
            .Add(a, CadClassificationDecision.Include).Add(b, CadClassificationDecision.Include) });
        var y = Derive(session, initial with { Classification = initial.Classification
            .Add(b, CadClassificationDecision.Include).Add(a, CadClassificationDecision.Include) });
        Assert.Equal(x.Elements.ToArray(), y.Elements.ToArray());
        Assert.Equal(x.Plane, y.Plane);
        Assert.Equal(x.CropPlane, y.CropPlane);
        Assert.Equal(x.Nodes.Select(n => n.Point), y.Nodes.Select(n => n.Point));
        Assert.Equal(x.Nodes.SelectMany(n => n.Endpoints), y.Nodes.SelectMany(n => n.Endpoints));
        Assert.Equal(x.Chains.SelectMany(c => c.Steps), y.Chains.SelectMany(c => c.Steps));
        Assert.Equal(x.Normalizations.ToArray(), y.Normalizations.ToArray());
        Assert.Equal(x.Merges.ToArray(), y.Merges.ToArray());
        Assert.Equal(x.GapEdges.ToArray(), y.GapEdges.ToArray());
        Assert.Equal(x.Findings.ToArray(), y.Findings.ToArray());
        Assert.Equal(x.ScaleCandidates.SelectMany(c => c.Evidence), y.ScaleCandidates.SelectMany(c => c.Evidence));
        Assert.Equal(x.ConfirmedMetersPerDrawingUnit, y.ConfirmedMetersPerDrawingUnit);
    }

    [Fact]
    public void CapacityIsSharedWithBlockOneAndTerminalResultsExposeNoPartialGraph()
    {
        var doc = new CadPlacementDocument();
        for (int i = 0; i < 2048; i++)
            Add(doc, Line(i, 0, i + 1, 0));
        Add(doc, Line(0, 0, 0, 1));
        var session = Session(doc);
        const long ceiling = 1 << 26;
        long costWithoutPlacement = CadSourceTopology.Analyze(session, new(), Token).Charged;
        long placement = session.Placement.Charged;
        var normal = CandidateRun.Run(session, new(), ceiling, Token);
        Assert.NotEmpty(normal.Nodes);
        long low = placement + costWithoutPlacement, high = ceiling;
        while (high - low > 1)
        {
            long middle = (low + high) / 2;
            if (CandidateRun.Run(session, new(), middle, Token).Status == CadSourceTopologyStatus.ResourceFailure)
                low = middle;
            else
                high = middle;
        }
        long blockTwo = high - placement - costWithoutPlacement;
        long overlappingBudget = placement + Math.Max(costWithoutPlacement, blockTwo);
        Assert.Equal(CadSourceTopologyStatus.ResourceFailure,
            CandidateRun.Run(session, new(), overlappingBudget, Token).Status);
        var limited = CandidateRun.Run(session, new(), high - 1, Token);
        Assert.Null(limited.Source);
        Assert.Empty(limited.Nodes);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancelled = CadContourCandidate.Derive(session, new(), cts.Token);
        Assert.Equal(CadSourceTopologyStatus.Cancelled, cancelled.Status);
        Assert.Empty(cancelled.Nodes);
    }

    private static CadContourCandidateResult Derive(CadImportSession session, CadImportDecisions? decisions = null) =>
        CadContourCandidate.Derive(session, decisions ?? new(), Token);
    private static CadImportSession Session(CadPlacementDocument doc) => CadImportSession.Create(doc.Build(), Token);
    private static ImportEntityId Add(CadPlacementDocument doc, RawGeometry geometry, RawSupport support = RawSupport.Extracted) =>
        new(doc.Add(doc.Model, geometry, support));
    private static ImportEndpointId End(ImportEntityId id, bool start = false) =>
        new(id, start ? ImportEndpoint.Start : ImportEndpoint.End);
    private static CadCandidateElement Element(CadContourCandidateResult result, ImportEntityId id) =>
        Assert.Single(result.Elements, element => element.Id == id);
    private static CadCropRectangle Crop(CadPlacementDocument doc, ImportEntityId first, ImportEntityId second) =>
        new(doc.Model, new(first, CadCropPointRole.Start), new(first, CadCropPointRole.End),
            new(second, CadCropPointRole.End), new(-.125, -.125), new(2.125, 2.125));
    private static RawArc Arc(RawPoint center, RawVector normal) => new(center, 1, new(0), new(1), normal, 0);
    private static RawSpline Spline(RawPoint[] points, double[]? weights = null) =>
        CadSplineEvaluationTests.Raw(2, points, [0, 0, 0, 1, 1, 1], weights);
    private static RawDimension Dimension(double factor) => new(RawDimensionKind.Aligned, 1, default, default, default,
        new(0, 0, 1), [new(RawDimensionPointRole.First, new(new(0, 0, 0), RawFrame.Owner)),
            new(RawDimensionPointRole.Second, new(new(2, 0, 0), RawFrame.Owner))],
        default, RawField<double>.Stored(2), new(null, RawField<double>.Read(factor), RawField<double>.Read(1),
            RawField<int>.Read(4), RawField<double>.Read(0), default, false),
        null, default, default, default, default, default, default, default);

    private static (ImportEntityId First, ImportEntityId Second) Ring(CadPlacementDocument doc, double z = 0,
        RawBlockId? space = null)
    {
        var id = space ?? doc.Model;
        var a = doc.Add(id, Line(0, 0, 2, 0, z, z));
        var b = doc.Add(id, Line(2, 0, 2, 2, z, z));
        doc.Add(id, Line(2, 2, 0, 2, z, z));
        doc.Add(id, Line(0, 2, 0, 0, z, z));
        return (new(a), new(b));
    }
}
