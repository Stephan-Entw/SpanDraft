using SpanDraft.Import;
using SpanDraft.Import.Placement;
using SpanDraft.Import.Topology;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed class CadSourceTopologyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OneRelevantSpaceIsDerivedAndPlacementIsReused()
    {
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawUnsupported("TEXT"), RawSupport.Unsupported);
        var paper = doc.Block(RawBlockKind.PaperSpace);
        Ring(doc, paper);
        int checks = 0;
        var session = CadImportSession.Create(doc.Build(), new PlacementLimits(1 << 20, Checkpoint: () => checks++), Token);
        int before = checks;
        var first = Analyze(session);
        Assert.Equal(paper, first.Space);
        Assert.Equal(CadSourceTopologyStatus.Analyzed, first.Status);
        Assert.Equal(CadSourceComponentKind.ClosedCycle, Assert.Single(first.Components).Kind);
        Assert.Equal(paper, Analyze(session, new(paper)).Space);
        Assert.Equal(before, checks);
    }

    [Theory]
    [InlineData(RawBlockKind.ModelSpace)]
    [InlineData(RawBlockKind.PaperSpace)]
    public void IdenticalNestedGeometryInDifferentSpacesNeverConnects(RawBlockKind firstKind)
    {
        var doc = new CadPlacementDocument();
        var first = firstKind == RawBlockKind.ModelSpace ? doc.Model : doc.Block(firstKind);
        var second = doc.Block(RawBlockKind.PaperSpace);
        var definition = doc.Block();
        var inner = doc.Block();
        Ring(doc, inner);
        var innerInsert = doc.Add(definition, Insert(inner));
        doc.Add(first, Insert(definition));
        var selectedInsert = doc.Add(second, Insert(definition));
        var session = Session(doc);
        var unresolved = Analyze(session);
        Assert.Equal(CadSourceTopologyStatus.DecisionRequired, unresolved.Status);
        Assert.Contains(unresolved.Findings, f => f.Issue == CadSourceIssue.DrawingSpaceRequired);
        Assert.Equal(new[] { first, second }, unresolved.PlausibleSpaces);
        Assert.Empty(unresolved.Nodes);

        var result = Analyze(session, new(second));
        Assert.Equal(CadSourceTopologyStatus.Analyzed, result.Status);
        Assert.Equal(second, result.Space);
        Assert.Equal(4, result.Nodes.Length);
        Assert.All(result.Nodes, node => Assert.All(node.Endpoints, endpoint =>
        {
            Assert.Equal(2, node.Endpoints.Length);
            Assert.Equal(new[] { selectedInsert, innerInsert }, endpoint.Segment.Path.Select(i => i.Insert));
        }));
    }

    [Fact]
    public void StaleSpaceAndSourceIdsAreReportedWithoutSubstitution()
    {
        var doc = new CadPlacementDocument();
        Ring(doc, doc.Model);
        var session = Session(doc);
        RawBlockId unknownSpace = new(97);
        var staleSpace = Analyze(session, new(unknownSpace));
        Assert.Null(staleSpace.Space);
        Assert.Empty(staleSpace.Nodes);
        Assert.Contains(staleSpace.Findings, f => f.Issue == CadSourceIssue.StaleDrawingSpace && f.Space == unknownSpace);

        ImportEntityId missing = new(new RawEntityId(97));
        var staleSource = Analyze(session, new CadImportDecisions
        {
            Classification = new CadImportDecisions().Classification.Add(missing, CadClassificationDecision.Exclude),
        });
        Assert.Equal(CadSourceTopologyStatus.DecisionRequired, staleSource.Status);
        Assert.Contains(staleSource.Findings, f => f.Issue == CadSourceIssue.StaleClassification && f.Subject == missing);
        Assert.Single(staleSource.Components);
    }

    [Theory]
    [InlineData("DIMENSION", true)]
    [InlineData("HATCH", true)]
    [InlineData("VIEWPORT", true)]
    [InlineData("TEXT", true)]
    [InlineData("MTEXT", true)]
    [InlineData("LEADER", true)]
    [InlineData("MULTILEADER", true)]
    [InlineData("POINT", true)]
    [InlineData("TOLERANCE", true)]
    [InlineData("ATTRIB", true)]
    [InlineData("ATTDEF", true)]
    [InlineData("ACAD_PROXY_ENTITY", false)]
    [InlineData("REGION", false)]
    [InlineData("MLINE", false)]
    [InlineData("UNFAMILIAR_GRAPHIC", false)]
    public void SourceTypeDistinguishesKnownAuxiliaryFromUnknownGeometry(string type, bool auxiliary)
    {
        var doc = new CadPlacementDocument();
        Ring(doc, doc.Model);
        var id = doc.Add(doc.Model, new RawUnsupported(type), RawSupport.Unsupported);
        doc.Lose(id, CadImpact.GeometryUnavailable);
        var result = Analyze(Session(doc));
        Assert.Equal(auxiliary ? CadSourceTopologyStatus.Analyzed : CadSourceTopologyStatus.Blocked, result.Status);
        Assert.Equal(auxiliary ? CadSourceRole.Auxiliary : CadSourceRole.Unsupported,
            Assert.Single(result.Elements, e => e.Entity.Id.Entity == id).Role);
        Assert.Equal(4, Assert.Single(result.Components).Members.Length);
        if (!auxiliary)
            Assert.Contains(result.Findings, f => f.Issue == CadSourceIssue.UnsupportedRelevance && f.Subject?.Entity == id);
    }

    [Fact]
    public void SourceLossStaysBlockingAndOnlyTheAddressedInstanceCanBeExcluded()
    {
        var doc = new CadPlacementDocument();
        var def = doc.Block();
        var rawId = doc.Add(def, Line(0, 0, 1, 0));
        var first = doc.Add(doc.Model, Insert(def));
        var second = doc.Add(doc.Model, Insert(def, new(2, 0, 0)));
        var unavailable = new ImportEntityId(doc.Add(doc.Model, Line(8, 0, 9, 0), RawSupport.Incomplete));
        var firstId = new ImportEntityId(rawId, [new(first, 0, 0)]);
        var secondId = new ImportEntityId(rawId, [new(second, 0, 0)]);
        var result = Analyze(Session(doc), new CadImportDecisions
        {
            Classification = new CadImportDecisions().Classification
                .Add(firstId, CadClassificationDecision.Exclude)
                .Add(secondId, CadClassificationDecision.Include)
                .Add(unavailable, CadClassificationDecision.Exclude),
        });
        Assert.Equal(CadSourceTopologyStatus.Blocked, result.Status);
        Assert.Contains(result.Findings, f => f.Issue == CadSourceIssue.InvalidClassification && f.Subject == unavailable);
        Assert.Contains(result.Findings, f => f.Issue == CadSourceIssue.SourceUnavailable && f.Subject == unavailable);
        Assert.Equal(secondId, Assert.Single(Assert.Single(result.Components).Members));
        Assert.Equal(CadSourceRole.Excluded, Assert.Single(result.Elements, e => e.Entity.Id == firstId).Role);
        Assert.Equal(CadSourceRole.Included, Assert.Single(result.Elements, e => e.Entity.Id == secondId).Role);
    }

    [Fact]
    public void LayerAndLinetypeDoNotExcludeVerifiedGeometryOrLeakOtherSpaceLoss()
    {
        var doc = new CadPlacementDocument();
        var id = Ring(doc, doc.Model);
        var paper = doc.Block(RawBlockKind.PaperSpace);
        var loss = doc.Add(paper, new RawUnsupported("REGION"), RawSupport.Unsupported);
        doc.Lose(loss, CadImpact.GeometryUnavailable);
        var raw = doc.Build();
        var source = raw.Entities[0] with
        {
            LayerName = "CONSTRUCTION",
            LineType = new(RawLineTypeMode.Explicit, null, "CENTER", 1),
        };
        var session = CadImportSession.Create(raw with { Entities = raw.Entities.SetItem(0, source) }, Token);
        var result = Analyze(session, new(doc.Model));
        Assert.Equal(CadSourceTopologyStatus.Analyzed, result.Status);
        Assert.Empty(result.Findings);
        Assert.Contains(new ImportEntityId(id), Assert.Single(result.Components).Members);
        Assert.Equal(CadSourceTopologyStatus.Blocked, Analyze(session, new(paper)).Status);
    }

    [Fact]
    public void OmittedInventoryAndUnownedUnknownGeometryBlockAnExplicitSpace()
    {
        var doc = new CadPlacementDocument();
        Ring(doc, doc.Model);
        var unassigned = doc.Block(RawBlockKind.Unassigned);
        var unknown = doc.Add(unassigned, new RawUnsupported("UNFAMILIAR_GRAPHIC"), RawSupport.Incomplete);
        var raw = doc.Build() with
        {
            Diagnostics = [new(CadDiagnosticCode.DiagnosticsOmitted, CadDiagnosticSeverity.Warning,
                CadReadStep.Extraction, CadImpact.ContourCompletenessUncertain, default, "Details were omitted.")],
        };
        var result = Analyze(CadImportSession.Create(raw, Token), new(doc.Model));
        Assert.Equal(CadSourceTopologyStatus.Blocked, result.Status);
        Assert.Contains(result.Findings, f => f.RawDiagnostic?.Code == CadDiagnosticCode.DiagnosticsOmitted);
        Assert.Contains(result.Findings, f => f.Issue == CadSourceIssue.SourceUnavailable && f.Subject?.Entity == unknown);
        Assert.Single(result.Components);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClipBlocksPotentialDescendantsButNotProvenAuxiliaryContent(bool auxiliary)
    {
        var doc = new CadPlacementDocument();
        Ring(doc, doc.Model);
        var definition = doc.Block();
        doc.Add(definition, auxiliary ? new RawUnsupported("POINT") : Line(0, 0, 1, 0));
        var insert = new ImportEntityId(doc.Add(doc.Model, Insert(definition, clip: Clip())));
        var result = Analyze(Session(doc));
        Assert.Equal(auxiliary ? CadSourceTopologyStatus.Analyzed : CadSourceTopologyStatus.Blocked, result.Status);
        Assert.Equal(!auxiliary, result.Findings.Any(f => f.Issue == CadSourceIssue.UnresolvedClip && f.Subject == insert));
        Assert.Equal(4, Assert.Single(result.Components).Members.Length);
    }

    [Fact]
    public void ThicknessAndWidthRemainVisibleAndCannotBeConfirmedAsEdges()
    {
        var doc = new CadPlacementDocument();
        var line = new ImportEntityId(doc.Add(doc.Model, Line(0, 0, 2, 0) with { Thickness = 3 }));
        var polyline = new ImportEntityId(doc.Add(doc.Model, Polyline() with { ConstantWidth = RawField<double>.Stored(2) }));
        var result = Analyze(Session(doc), new CadImportDecisions
        {
            Classification = new CadImportDecisions().Classification.Add(line, CadClassificationDecision.Include)
                .Add(polyline, CadClassificationDecision.Exclude),
        });
        Assert.Equal(CadSourceTopologyStatus.Blocked, result.Status);
        Assert.Empty(result.Nodes);
        Assert.All(result.Curves, c => Assert.False(c.UsableForTopology));
        Assert.Equal(2, result.Findings.Count(f => f.Issue == CadSourceIssue.UnsupportedSourceEffect));
        Assert.Equal(2, result.Findings.Count(f => f.Issue == CadSourceIssue.InvalidClassification));
        Assert.Equal(3, Assert.IsType<RawLine>(result.Elements[0].Entity.Source.Geometry).Thickness);
        Assert.Equal(2, Assert.IsType<RawPolyline>(result.Elements[1].Entity.Source.Geometry).ConstantWidth.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyExactlyEqualLineAndArcEndpointsConnect(bool oneStep)
    {
        var doc = new CadPlacementDocument();
        var a = doc.Add(doc.Model, Line(0, 0, oneStep ? Math.BitIncrement(1) : 1, 0));
        var b = doc.Add(doc.Model, new RawArc(default, 1, new(0), new(1), new(0, 0, 1), 0));
        var result = Analyze(Session(doc));
        Assert.Equal(oneStep ? 2 : 1, result.Components.Length);
        Assert.Equal(oneStep ? 4 : 3, result.Nodes.Length);
        var common = Assert.Single(result.Nodes, n => n.Point == new PlacedPoint(1, 0, 0));
        ImportEndpointId start = new(new(b), ImportEndpoint.Start);
        ImportEndpointId end = new(new(a), ImportEndpoint.End);
        Assert.Equal(oneStep ? [start] : new[] { end, start }, common.Endpoints.ToArray());
    }

    [Theory]
    [InlineData(false, false, CadSourceComponentKind.ClosedCycle)]
    [InlineData(true, false, CadSourceComponentKind.OpenChain)]
    [InlineData(false, true, CadSourceComponentKind.Branched)]
    public void ConnectivityClassifiesRingsChainsAndBranches(bool broken, bool branch, CadSourceComponentKind expected)
    {
        var doc = new CadPlacementDocument();
        Ring(doc, doc.Model, broken: broken);
        if (branch)
            doc.Add(doc.Model, Line(0, 0, -1, 0));
        var result = Analyze(Session(doc));
        Assert.Equal(expected, Assert.Single(result.Components).Kind);
        Assert.Equal(expected == CadSourceComponentKind.ClosedCycle ? CadSourceTopologyStatus.Analyzed :
            CadSourceTopologyStatus.DecisionRequired, result.Status);
    }

    [Fact]
    public void PolylineSegmentsAndClosedSourcesKeepTheirSourceSemantics()
    {
        var doc = new CadPlacementDocument();
        var polyline = doc.Add(doc.Model, Polyline());
        var circle = doc.Add(doc.Model, new RawCircle(new(4, 0, 0), 1, new(0, 0, 1), 0));
        var closed = doc.Add(doc.Model, CadSplineEvaluationTests.Raw(2,
            [new(10, 0, 0), new(11, 1, 0), new(10, 0, 0)], [0, 0, 0, 1, 1, 1]) with
            { Flags = RawField<int>.Stored(1) });
        var result = Analyze(Session(doc));
        Assert.Equal(new int?[] { 0, 1 }, result.Curves.Where(c => c.Id.Entity == polyline).Select(c => c.Id.SourceSegment));
        Assert.All(result.Nodes, n => Assert.All(n.Endpoints, end => Assert.Equal(polyline, end.Segment.Entity)));
        Assert.Equal(new[] { circle, closed }, result.Components
            .Where(c => c.Kind == CadSourceComponentKind.IntrinsicallyClosed).Select(c => Assert.Single(c.Members).Entity));
        Assert.All(result.Curves.Where(c => c.IsClosed), c => { Assert.Null(c.Start); Assert.Null(c.End); });
    }

    [Fact]
    public void OnlyTrueOpenSplineEndpointsCanEnterTheGraph()
    {
        var doc = new CadPlacementDocument();
        var id = new ImportEntityId(doc.Add(doc.Model, CadSplineEvaluationTests.Raw(2,
            [new(0, 0, 0), new(1, 2, 0), new(2, 0, 0)], [0, 0, 0, 1, 1, 1])));
        doc.Add(doc.Model, Line(1, 1, 1, 2));
        var session = Session(doc);
        var approximation = Assert.Single(CadCurveDerivation.Derive(session.Placement, .05, Token).Approximations);
        Assert.Contains(new PlacedPoint(1, 1, 0), approximation.Nodes[1..^1]);
        var result = Analyze(session);
        Assert.Equal(2, result.Components.Length);
        Assert.Equal(new[] { approximation.SourceStart!.Value, approximation.SourceEnd!.Value },
            result.Nodes.Where(n => n.Endpoints.Any(e => e.Segment == id)).Select(n => n.Point));
        Assert.Single(Assert.Single(result.Nodes, n => n.Point == new PlacedPoint(1, 1, 0)).Endpoints);
    }

    [Fact]
    public void FitOnlyCannotAppearAsASourceCurve()
    {
        var doc = new CadPlacementDocument();
        var fit = doc.Add(doc.Model, CadSplineEvaluationTests.Raw(3, [], []) with
        {
            FitPoints = [new(0, 0, 0), new(1, 3, 0), new(3, 1, 0), new(4, 0, 0)],
            KnotParameterization = RawField<int>.Stored(0),
            AdditionalFlags = RawField<int>.Stored(9),
        });
        Ring(doc, doc.Model);
        var result = Analyze(Session(doc));
        Assert.Equal(CadSourceTopologyStatus.Blocked, result.Status);
        Assert.Contains(result.Findings, f => f.Issue == CadSourceIssue.FitOnlyUnqualified && f.Subject?.Entity == fit);
        Assert.DoesNotContain(result.Curves, curve => curve.Id.Entity == fit);
    }

    [Fact]
    public void ComponentsAndFindingsHaveStableStructureAcrossDecisionMapInsertionOrders()
    {
        var doc = new CadPlacementDocument();
        var first = Ring(doc, doc.Model);
        var second = Ring(doc, doc.Model, x: 10);
        var session = Session(doc);
        var pairs = new[] { new ImportEntityId(second), new ImportEntityId(first), new ImportEntityId(new(90)),
            new ImportEntityId(new(89)) };
        var a = Analyze(session, Decisions(pairs));
        var b = Analyze(session, Decisions(pairs.Reverse()));
        Assert.Equal(a.Status, b.Status);
        Assert.Equal(a.Space, b.Space);
        Assert.Equal(a.PlausibleSpaces.ToArray(), b.PlausibleSpaces.ToArray());
        Assert.Equal(a.Elements.ToArray(), b.Elements.ToArray());
        Assert.Equal(a.Curves.ToArray(), b.Curves.ToArray());
        Assert.Equal(a.Findings.ToArray(), b.Findings.ToArray());
        Assert.Equal(a.Nodes.Select(n => n.Point), b.Nodes.Select(n => n.Point));
        Assert.Equal(a.Nodes.SelectMany(n => n.Endpoints), b.Nodes.SelectMany(n => n.Endpoints));
        Assert.Equal(a.Components.Select(c => c.Kind), b.Components.Select(c => c.Kind));
        Assert.Equal(a.Components.SelectMany(c => c.Members), b.Components.SelectMany(c => c.Members));
        Assert.Equal(new[] { first, second }, a.Components.Select(c => c.Members[0].Entity));
        Assert.All(a.Components, c => Assert.Equal(CadSourceComponentKind.ClosedCycle, c.Kind));

        static CadImportDecisions Decisions(IEnumerable<ImportEntityId> order) => new()
        {
            Classification = new CadImportDecisions().Classification.AddRange(
                order.Select(id => KeyValuePair.Create(id, CadClassificationDecision.Include))),
        };
    }

    [Fact]
    public void GlobalPlacementFailureAndCancellationCannotBecomeAnAnalysis()
    {
        var doc = new CadPlacementDocument();
        Ring(doc, doc.Model);
        var failed = Analyze(CadImportSession.Create(doc.Build(), new PlacementLimits(1), Token));
        Assert.Equal(CadSourceTopologyStatus.ResourceFailure, failed.Status);
        Assert.Equal(CadSourceIssue.PlacementFailed, Assert.Single(failed.Findings).Issue);
        Assert.Empty(failed.Curves);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancelled = Analyze(CadImportSession.Create(doc.Build(), cts.Token));
        Assert.Equal(CadSourceTopologyStatus.Cancelled, cancelled.Status);
        Assert.Empty(cancelled.Nodes);
    }

    [Fact]
    public void BudgetAndMidGraphCancellationDiscardTheWholeResult()
    {
        const int edgeCount = 4096;
        var doc = new CadPlacementDocument();
        for (int i = 0; i < edgeCount; i++)
            doc.Add(doc.Model, Line(i, 0, i + 1, 0));
        var session = Session(doc);
        const int budget = edgeCount * 1200;
        var complete = SourceTopologyRun.Analyze(session, new(), budget, Token);
        Assert.Equal(edgeCount + 1, complete.Nodes.Length);
        Assert.Equal(CadSourceComponentKind.OpenChain, Assert.Single(complete.Components).Kind);

        var exhausted = SourceTopologyRun.Analyze(session, new(), budget / 2, Token);
        Assert.Equal(CadSourceTopologyStatus.ResourceFailure, exhausted.Status);
        Assert.Equal(CadSourceIssue.ResourceLimit, Assert.Single(exhausted.Findings).Issue);
        Assert.Empty(exhausted.Curves);
        Assert.Empty(exhausted.Nodes);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        int checkpoints = 0;
        var cancelled = SourceTopologyRun.Analyze(session, new(), budget, cts.Token, () =>
        {
            if (++checkpoints == edgeCount * 6)
                cts.Cancel();
        });
        Assert.Equal(CadSourceTopologyStatus.Cancelled, cancelled.Status);
        Assert.Empty(cancelled.Nodes);
        Assert.Empty(cancelled.Components);
    }

    [Fact]
    public void ExplicitSelectionRejectsEmptyAndStaleAndIgnoresUnselectedUnknownGeometry()
    {
        var doc = new CadPlacementDocument();
        var line = doc.Add(doc.Model, Line(0, 0, 1, 0));
        var unknown = doc.Add(doc.Model, new RawUnsupported("MYSTERY"), RawSupport.Unsupported);
        var session = Session(doc);
        var chosen = System.Collections.Immutable.ImmutableHashSet.Create(new ImportEntityId(line));
        var result = Analyze(session, new(doc.Model) { SelectedElements = chosen });
        Assert.DoesNotContain(result.Findings, f => f.Issue == CadSourceIssue.UnsupportedRelevance);
        Assert.Contains(result.Curves, c => c.Entity.Id == new ImportEntityId(line));
        var invalid = Analyze(session, new(doc.Model) { SelectedElements = chosen.Add(new ImportEntityId(unknown)) });
        Assert.Contains(invalid.Findings, f => f.Issue == CadSourceIssue.UnsupportedRelevance);
        var empty = Analyze(session, new(doc.Model) { SelectedElements = chosen.Clear() });
        Assert.Contains(empty.Findings, f => f.Issue == CadSourceIssue.NoRelevantGeometry);
        var stale = Analyze(session, new(doc.Model) { SelectedElements = chosen.Add(new(new RawEntityId(99999))) });
        Assert.Contains(stale.Findings, f => f.Issue == CadSourceIssue.StaleClassification);
        Assert.Contains(Analyze(session, new(doc.Model)).Findings, f => f.Issue == CadSourceIssue.UnsupportedRelevance);
    }

    [Fact]
    public void ExplicitSelectionRetainsReaderNoticesButStillBlocksReaderExceptions()
    {
        var doc = new CadPlacementDocument();
        var id = doc.Add(doc.Model, Line(0, 0, 1, 0));
        var notice = new CadDiagnostic(CadDiagnosticCode.ReaderNotice, CadDiagnosticSeverity.Warning,
            CadReadStep.Reader, CadImpact.ContourCompletenessUncertain, default, "Reader notice");
        var raw = doc.Build() with { Diagnostics = [notice] };
        var decisions = new CadImportDecisions(doc.Model) { SelectedElements = System.Collections.Immutable.ImmutableHashSet.Create(new ImportEntityId(id)) };
        var result = Analyze(CadImportSession.Create(raw, Token), decisions);
        Assert.DoesNotContain(result.Findings, f => f.Issue == CadSourceIssue.SourceCompletenessUncertain);
        var legacy = Analyze(CadImportSession.Create(raw, Token), new(doc.Model));
        Assert.Contains(legacy.Findings, f => f.Issue == CadSourceIssue.SourceCompletenessUncertain);
        var exception = raw with { Diagnostics = [notice with { ReaderException = "failure" }] };
        Assert.Contains(Analyze(CadImportSession.Create(exception, Token), decisions).Findings,
            f => f.Issue == CadSourceIssue.SourceCompletenessUncertain);
    }

    [Fact]
    public void ExplicitSelectionScopesFitOnlyAndIncompleteGeometry()
    {
        var doc = new CadPlacementDocument();
        var line = doc.Add(doc.Model, Line(0, 0, 1, 0));
        var spline = doc.Add(doc.Model, CadSplineEvaluationTests.Raw(3, [], []) with
        {
            FitPoints = [new(0, 0, 0), new(1, 3, 0), new(3, 1, 0), new(4, 0, 0)],
            KnotParameterization = RawField<int>.Stored(0), AdditionalFlags = RawField<int>.Stored(9),
        });
        var missing = doc.Add(doc.Model, Line(2, 0, 3, 0), RawSupport.Incomplete);
        var session = Session(doc);
        var one = System.Collections.Immutable.ImmutableHashSet.Create(new ImportEntityId(line));
        Assert.DoesNotContain(Analyze(session, new(doc.Model) { SelectedElements = one }).Findings,
            f => f.Issue is CadSourceIssue.FitOnlyUnqualified or CadSourceIssue.SourceUnavailable);
        Assert.Contains(Analyze(session, new(doc.Model) { SelectedElements = one.Add(new(spline)) }).Findings,
            f => f.Issue == CadSourceIssue.FitOnlyUnqualified);
        Assert.Contains(Analyze(session, new(doc.Model) { SelectedElements = one.Add(new(missing)) }).Findings,
            f => f.Issue == CadSourceIssue.SourceUnavailable);
    }

    [Fact]
    public void ExplicitSelectionDistinguishesInstancesAndBlocksSelectedClip()
    {
        var doc = new CadPlacementDocument(); var block = doc.Block();
        var line = doc.Add(block, Line(0, 0, 1, 0));
        var plain = doc.Add(doc.Model, Insert(block));
        var clipped = doc.Add(doc.Model, Insert(block, new(2, 0, 0), clip: Clip()));
        var good = new ImportEntityId(line, [new(plain, 0, 0)]);
        var bad = new ImportEntityId(line, [new(clipped, 0, 0)]);
        var session = Session(doc);
        var selected = System.Collections.Immutable.ImmutableHashSet.Create(good);
        var result = Analyze(session, new(doc.Model) { SelectedElements = selected });
        Assert.DoesNotContain(result.Findings, f => f.Issue == CadSourceIssue.UnresolvedClip);
        Assert.Contains(result.Curves, c => c.Id == good);
        Assert.DoesNotContain(result.Curves, c => c.Id == bad);
        Assert.Contains(Analyze(session, new(doc.Model) { SelectedElements = selected.Add(bad) }).Findings,
            f => f.Issue == CadSourceIssue.UnresolvedClip);
    }

    [Fact]
    public void ExplicitSelectionRejectsUnavailableInsertAndConflictingDecisions()
    {
        var doc = new CadPlacementDocument(); var block = doc.Block();
        var insert = doc.Add(doc.Model, Insert(block, scale: new(0, 1, 1)));
        var line = doc.Add(doc.Model, Line(0, 0, 1, 0));
        var ids = System.Collections.Immutable.ImmutableHashSet.Create(new ImportEntityId(insert));
        var session = Session(doc);
        Assert.NotEqual(CadSourceTopologyStatus.Analyzed, Analyze(session, new(doc.Model) { SelectedElements = ids }).Status);
        var choices = new CadImportDecisions(doc.Model) { SelectedElements = ids.Add(new(line)),
            Classification = new CadImportDecisions().Classification.Add(new(line), CadClassificationDecision.Include) };
        Assert.Contains(Analyze(session, choices).Findings, f => f.Issue == CadSourceIssue.InvalidClassification);
    }

    [Fact]
    public void ExplicitSelectionCannotSuppressUnlocatedStructuredLoss()
    {
        var doc = new CadPlacementDocument();
        var line = doc.Add(doc.Model, Line(0, 0, 1, 0));
        var loss = new CadDiagnostic(CadDiagnosticCode.SourceInventoryMismatch, CadDiagnosticSeverity.Warning,
            CadReadStep.Extraction, CadImpact.ContourCompletenessUncertain, default, "Missing inventory");
        var session = CadImportSession.Create(doc.Build() with { Diagnostics = [loss] }, Token);
        var selected = System.Collections.Immutable.ImmutableHashSet.Create(new ImportEntityId(line));
        var result = Analyze(session, new(doc.Model) { SelectedElements = selected });
        Assert.Equal(CadSourceTopologyStatus.Blocked, result.Status);
        Assert.Contains(result.Findings, f => f.RawDiagnostic == loss);
    }

    private static CadImportSession Session(CadPlacementDocument drawing) => CadImportSession.Create(drawing.Build(), Token);
    private static CadSourceTopologyResult Analyze(CadImportSession session, CadImportDecisions? decisions = null) =>
        CadSourceTopology.Analyze(session, decisions ?? new(), Token);

    private static RawEntityId Ring(CadPlacementDocument drawing, RawBlockId block, double x = 0, bool broken = false)
    {
        var first = drawing.Add(block, Line(x, 0, x + 1, 0));
        drawing.Add(block, Line(x + 1, 0, x + 1, 1));
        drawing.Add(block, Line(x + 1, 1, x, 1));
        if (!broken)
            drawing.Add(block, Line(x, 1, x, 0));
        return first;
    }

    private static RawPolyline Polyline() => new(RawPolylineKind.Lightweight, RawFrame.Object, 0, RawField<double>.Stored(0),
        RawField<RawVector>.Stored(new(0, 0, 1)), default, default, default, default, default,
        [Vertex(0, 0), Vertex(1, 0), Vertex(1, 1)], [], null);

    private static RawVertex Vertex(double x, double y) => new(new(x, y, 0), null, 0, default,
        RawField<double>.Stored(0), default, default, default);
}
