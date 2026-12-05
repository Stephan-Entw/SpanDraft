using SpanDraft.Import.Curves;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun(CadImportSession session, CadImportDecisions initialDecisions,
    CadSourceTopologyResult source, long remaining, CancellationToken token)
{
    private sealed class BudgetExhausted : Exception;
    private static readonly SourceTopologyRun.SourceIdOrder SourceOrder = new();
    private readonly Dictionary<ImportEntityId, CurveView> curves = [];
    private readonly Dictionary<ImportEntityId, List<CurveView>> byEntity = [];
    private readonly Dictionary<ImportEntityId, PlacedEntity> instances = [];
    private readonly List<CurveView> selected = [];
    private readonly List<CadCandidateElement> elements = [];
    private readonly List<CadCandidateFinding> findings = [];
    private readonly List<CadEndpointNormalization> normalizations = [];
    private readonly List<CadAppliedMerge> merges = [];
    private readonly List<CadAppliedQuarterArcRepair> quarterArcRepairs = [];
    private readonly List<CadGapEdge> gaps = [];
    private readonly List<CadScaleCandidate> scaleCandidates = [];
    private readonly Dictionary<ImportEndpointId, BoundedVector> endpoints = [];
    private long charged;
    private CadCandidatePlane? cropPlane;
    private CadCandidatePlane? contourPlane;
    private double? confirmedScale;
    private PlaneCoordinate? physicalExtent;
    private CadImportDecisions decisions = initialDecisions;
    private CadExperimentalPlaneEvidence? experimentalPlane;
    private string? experimentalPlaneRefusal;

    private sealed record CurveView(CadSourceCurve Source, PlacedCurve? Analytic, SplineDefinition? Spline,
        BoundedVector? Start, BoundedVector? End)
    {
        internal ImportEntityId Id => Source.Id;
        internal BoundedVector Control(int index) => Source.Entity.Placement.Point(
            BoundedVector.Exact(((RawSpline)Source.Entity.Source.Geometry).ControlPoints[index]));
    }

    internal static CadContourCandidateResult Run(CadImportSession session, CadImportDecisions decisions,
        long budget, CancellationToken token, bool previewGraph = true)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(decisions);
        long afterPlacement = budget - session.Placement.Charged;
        var source = SourceTopologyRun.Analyze(session, decisions, afterPlacement, token, previewGraph: previewGraph);
        if (source.Status == CadSourceTopologyStatus.Cancelled)
            return Terminal(source.Status, CadCandidateIssue.Cancelled);
        if (source.Status == CadSourceTopologyStatus.ResourceFailure)
            return Terminal(source.Status, CadCandidateIssue.ResourceLimit);
        try
        {
            return new CandidateRun(session, decisions, source, afterPlacement - source.Charged, token).Derive();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Terminal(CadSourceTopologyStatus.Cancelled, CadCandidateIssue.Cancelled);
        }
        catch (BudgetExhausted)
        {
            return Terminal(CadSourceTopologyStatus.ResourceFailure, CadCandidateIssue.ResourceLimit);
        }
    }

    private static CadContourCandidateResult Terminal(CadSourceTopologyStatus status, CadCandidateIssue issue) =>
        new() { Status = status, Findings = [new(issue)] };

    private void Check() => token.ThrowIfCancellationRequested();

    private void Charge(long bytes)
    {
        if (bytes > remaining)
            throw new BudgetExhausted();
        remaining -= bytes;
        charged += bytes;
    }

    private void Report(CadCandidateFinding finding)
    {
        Charge(128); // record, list capacity and publication slot
        findings.Add(finding);
    }

    private CadContourCandidateResult Derive()
    {
        Check();
        if (source.Space is not { } space)
            return new() { Status = source.Status, Source = source };

        Index(space);
        Select(space);
        foreach (var curve in selected)
        {
            Check();
            if (curve.Source.IsClosed)
                continue;
            Charge(320); // two endpoint dictionary entries with bounded XYZ
            endpoints.Add(new(curve.Id, ImportEndpoint.Start), curve.Start!.Value);
            endpoints.Add(new(curve.Id, ImportEndpoint.End), curve.End!.Value);
        }

        Normalize(space);
        var planInputs = decisions;
        var automatic = decisions.AutomaticPreparation;
        if (automatic is null)
        {
            Repair();
            Connect(space);
        }
        int beforeChains = findings.Count;
        var (nodes, chains) = BuildChains();
        automatic?.Progress?.Report(CadImportPhase.Plane);
        var frame = ProveContourPlane(chains);
        CadPreparationPlan? preparation = null;
        if (automatic is not null && frame is not null && source.Status != CadSourceTopologyStatus.Blocked &&
            source.Findings.All(f => f.Issue is CadSourceIssue.OpenChain or CadSourceIssue.BranchedTopology))
        {
            if (experimentalPlane is { } plane && automatic.Approval?.AllowPlaneShift != true)
                preparation = new(session, planInputs, automatic.Tolerances, plane, null);
            else if (experimentalPlane is null &&
                decisions.Scale is { } scale && scale.Space == space && Positive(scale.MetersPerDrawingUnit))
            {
                bool explicitRepair = !decisions.Merges.IsDefaultOrEmpty || !decisions.GapCloses.IsDefaultOrEmpty ||
                    !decisions.QuarterArcRepairs.IsDefaultOrEmpty;
                if (explicitRepair || chains.Any(chain => chain.Kind == CadSourceComponentKind.OpenChain) &&
                    chains.All(chain => chain.Kind != CadSourceComponentKind.Branched))
                {
                    automatic.Progress?.Report(CadImportPhase.Connections);
                    int beforeRepair = findings.Count;
                    if (explicitRepair)
                        Repair();
                    else
                    {
                        var approval = automatic.Approval;
                        decisions = decisions with
                        {
                            ConnectionToleranceMeters = Math.Min(automatic.Tolerances.ConnectionMeters,
                                session.Parameters!.ContourToleranceMeters),
                            Connections = approval?.Plan.Connections is { } proposed
                                ? new(proposed, approval.Connections, true) : null,
                        };
                        Connect(space);
                        if (approval is null && connectionProposals is { Items.IsEmpty: false } proposals)
                            preparation = new(session, planInputs, automatic.Tolerances, null, proposals);
                    }
                    if (findings.Count == beforeRepair &&
                        (merges.Count != 0 || gaps.Count != 0 || quarterArcRepairs.Count != 0 || appliedConnections.Count != 0))
                    {
                        findings.RemoveRange(beforeChains, beforeRepair - beforeChains);
                        (nodes, chains) = BuildChains();
                        frame = ProveContourPlane(chains);
                    }
                }
            }
        }
        DeriveScale(space, frame);
        if (selected.Count == 0)
            Report(new(CadCandidateIssue.NoSelectedGeometry));

        bool blocked = source.Status == CadSourceTopologyStatus.Blocked ||
            findings.Any(f => f.Issue is CadCandidateIssue.CropUnknown or CadCandidateIssue.PlaneRefused);
        bool unresolved = source.Findings.Any(f => f.Issue is not (CadSourceIssue.OpenChain or CadSourceIssue.BranchedTopology))
            || findings.Any(f => f.Issue is not (CadCandidateIssue.ConflictingScaleEvidence or
                CadCandidateIssue.NormalizationAmbiguous));
        var status = blocked ? CadSourceTopologyStatus.Blocked : unresolved || preparation is not null
            ? CadSourceTopologyStatus.DecisionRequired : CadSourceTopologyStatus.Analyzed;
        Check();
        return new()
        {
            Status = status, Source = source, CropPlane = cropPlane, Plane = contourPlane, Elements = [.. elements],
            Nodes = nodes, Chains = chains, Normalizations = [.. normalizations], Merges = [.. merges],
            QuarterArcRepairs = [.. quarterArcRepairs],
            ConnectionProposals = connectionProposals, AppliedConnections = [.. appliedConnections],
            ApproximateMerges = [.. approximateMerges],
            ExperimentalPlane = experimentalPlane, ExperimentalPlaneRefusal = experimentalPlaneRefusal,
            ProvedFrame = frame, Charged = source.Charged + charged, Preparation = preparation, PhysicalExtentMeters = physicalExtent,
            GapEdges = [.. gaps], ScaleCandidates = [.. scaleCandidates],
            ConfirmedMetersPerDrawingUnit = confirmedScale, Findings = [.. findings],
        };
    }

    private void Index(RawBlockId space)
    {
        var analytic = new Dictionary<ImportEntityId, PlacedCurve>();
        foreach (var curve in session.Placement.Curves)
        {
            Check();
            Charge(96);
            allCurveIds.Add(curve.Id);
            if (curve.Entity.Space != space)
                continue;
            Charge(96);
            analytic.Add(curve.Id, curve);
        }
        foreach (var curve in session.Placement.DegenerateCurves)
        {
            Check();
            Charge(96);
            allCurveIds.Add(curve.Id);
        }
        foreach (var entity in session.Placement.Entities)
        {
            Check();
            Charge(96);
            instances.Add(entity.Id, entity);
        }

        foreach (var curve in source.Curves)
        {
            Check();
            if (!curve.UsableForTopology)
                continue;
            Charge(384); // view, both indices, and selection/result slots
            analytic.TryGetValue(curve.Id, out var primitive);
            var view = primitive switch
            {
                PlacedLine line => new CurveView(curve, line, null, line.StartBounds, line.EndBounds),
                PlacedConic conic => new CurveView(curve, conic, null, conic.Shape.Start, conic.Shape.End),
                _ => new CurveView(curve, null, curve.PreparedSpline!.Value.Definition,
                    curve.PreparedSpline.Value.Start, curve.PreparedSpline.Value.End),
            };
            curves.Add(curve.Id, view);
            if (!byEntity.TryGetValue(curve.Entity.Id, out var members))
            {
                Charge(128);
                byEntity.Add(curve.Entity.Id, members = []);
            }
            members.Add(view);
        }

    }

    private Planarity.ProvedFrame? ProveContourPlane(System.Collections.Immutable.ImmutableArray<CadCandidateChain> chains)
    {
        // A placed conic supplies a center and two independent vectors. For an exact XY support,
        // derive the frame directly and avoid rounding world-space center-plus-vector witnesses.
        if (selected.Count == 1 && selected[0].Analytic is PlacedConic { IsClosed: true } singleConic)
        {
            var shape = singleConic.Shape;
            if (IsExact(shape.Center) && IsExact(shape.U) && IsExact(shape.V) &&
                shape.U.Z.Value == 0 && shape.V.Z.Value == 0 &&
                !shape.U.Cross(shape.V).Z.MayBeZero)
            {
                var conicFrame = new Planarity.ProvedFrame(shape.Center,
                    new ObjectBasis(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)));
                contourPlane = new(CadPlaneStatus.Projected, conicFrame.Frame, null);
                return conicFrame;
            }
        }
        var witnesses = new List<Planarity.Witness>();
        foreach (var curve in selected)
        {
            Check();
            // Gap edges are straight and both of their endpoints are included among these witnesses.
            if (!curve.Source.IsClosed)
            {
                Add(curve.Id, endpoints[new(curve.Id, ImportEndpoint.Start)]);
                Add(curve.Id, endpoints[new(curve.Id, ImportEndpoint.End)]);
                if (appliedConnections.Count > 0 && movedCurves.Contains(curve.Id) && curve.Analytic is PlacedLine line)
                {
                    // Connection repair cannot make an out-of-plane source line admissible.
                    Add(curve.Id, line.StartBounds);
                    Add(curve.Id, line.EndBounds);
                }
            }
            if (curve.Analytic is PlacedConic conic)
                foreach (var point in conic.Shape.PlaneWitnesses)
                    Add(curve.Id, point);
            if (curve.Spline is { } spline)
                for (int i = 0; i < spline.ControlCount; i++)
                    Add(curve.Id, curve.Control(i));
        }

        if (witnesses.Count == 0)
        {
            contourPlane = new(CadPlaneStatus.Empty, null, null);
            return null;
        }
        if (witnesses.Any(w => !w.Point.IsFinite))
        {
            contourPlane = new(CadPlaneStatus.InsufficientPrecision, null, null);
            Report(new(CadCandidateIssue.PlaneRefused));
            return null;
        }
        var (status, frame, evidence) = Planarity.Prove(witnesses, Check);
        if (frame is { } proved && quarterArcRepairs.Count > 0 &&
            witnesses.All(w => w.Point.Z.Error == 0 && w.Point.Z.Value == proved.Origin.Z.Value))
        {
            // The analytic repair uses a common world-XY lattice, with an exact chosen origin.
            frame = new Planarity.ProvedFrame(Exact(proved.Origin.Point),
                new ObjectBasis(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)));
        }
        if (status == CadPlaneStatus.NotCoplanar &&
            (decisions.ExperimentalXyPlaneReconciliation || decisions.AutomaticPreparation is not null))
            frame = ReconcileXy(chains);
        contourPlane = new(status, frame?.Frame, evidence);
        if (frame is null)
            Report(new(CadCandidateIssue.PlaneRefused, evidence?.Curve));
        return frame;

        void Add(ImportEntityId id, BoundedVector point)
        {
            Check();
            Charge(160); // bounded XYZ with ID and list capacity
            witnesses.Add(new(point, id));
        }
    }

    private static int CompareEndpoints(ImportEndpointId first, ImportEndpointId second)
    {
        int compare = SourceOrder.Compare(first.Segment, second.Segment);
        return compare == 0 ? first.Endpoint.CompareTo(second.Endpoint) : compare;
    }

    private static BoundedVector Exact(PlacedPoint point) => new(point.X, point.Y, point.Z);
    private static bool IsExact(BoundedVector point) => point.IsFinite &&
        point.X.Error == 0 && point.Y.Error == 0 && point.Z.Error == 0;

    private static double UpperMagnitude(BoundedVector point) =>
        Bounded.Add(Bounded.Add(Bounded.Add(Math.Abs(point.X.Value), point.X.Error),
            Bounded.Add(Math.Abs(point.Y.Value), point.Y.Error)), Bounded.Add(Math.Abs(point.Z.Value), point.Z.Error));
}
