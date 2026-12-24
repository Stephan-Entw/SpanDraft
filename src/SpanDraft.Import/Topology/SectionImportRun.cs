using System.Collections.Immutable;
using SpanDraft.Import.Curves;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class SectionImportRun(CadContourCandidateResult candidate, CadImportDecisions decisions,
    double tolerance, long budget, CancellationToken token, Action<CadSourceNode>? converted, bool keepRoundedArcs)
{
    private sealed class Refusal(CadSectionImportIssue issue, ImportEntityId? subject = null, bool radialRepresentation = false,
        ImportEntityId? other = null) : Exception
    {
        internal bool RadialRepresentation { get; } = radialRepresentation;
        internal CadSectionImportFinding Finding { get; } = new(issue, subject, other);
    }

    private readonly Planarity.ProvedFrame frame = candidate.ProvedFrame!.Value;
    private readonly double scale = candidate.ConfirmedMetersPerDrawingUnit!.Value;
    private readonly bool approximateConnections = !candidate.AppliedConnections.IsEmpty &&
        (decisions.AutomaticPreparation is not null || decisions.Connections?.AllowApproximation == true);
    private readonly double? repairLimit = RepairLimit(candidate, decisions);
    private readonly Dictionary<ImportEndpointId, Joint> joints = [];
    private readonly Dictionary<ImportEntityId, PlacedCurve> analytic = [];
    private readonly Dictionary<ImportEntityId, BoundedVector> envelopes = [];
    private readonly Dictionary<ImportEntityId, CadCurveApproximation> approximations = [];
    private readonly Dictionary<CadGapId, CadGapEdge> gaps = [];
    private readonly HashSet<ImportEndpointId> moved = [];
    private readonly HashSet<ImportEntityId> polygonalCircles = [];
    // Arcs with an approved approximate repair: they may be fitted to their repaired end points.
    private readonly HashSet<ImportEntityId> refittable = [];
    private readonly HashSet<CadMeterPointId> repairedJoints = [];
    private readonly Dictionary<CadMeterPointId, PlacedPoint> polygonalJoints = [];
    private readonly List<CadMeterPoint> points = [];
    private readonly Dictionary<ImportEntityId, CadMeterSegment> exactSegments = [];
    private readonly Dictionary<CadMeterSegment, ImmutableArray<HomogeneousPoint>> sourceHulls = [];
    internal sealed record PreliminaryApproximation(int SegmentCount, int AnalyticArcCount, int ApproximatedSegmentCount,
        int PolygonalSourceArcCount, double Stage5BoundMeters, double ConversionBoundMeters);

    private Action<PreliminaryApproximation>? observeApproximation;
    private long charged;
    private double conversionBound;
    private double repairBound;
    // Displacement of the arcs fitted to repaired ends, in metres. It is part of the repair, not of the conversion.
    private double refitBound;
    // Whether an arc was kept that only fits its circle within the rounding of the stored coordinates.
    private bool keptRoundedArcs;
    private double refinementBound;

    private readonly record struct Joint(CadMeterPointId Id, PlacedPoint Placed, double Error);
    private readonly record struct Ring(CadMeterRing Geometry, ImmutableArray<ImportEntityId> Sources);

    internal static CadSectionImportResult Run(CadImportSession session, CadImportDecisions decisions,
        long budget, CancellationToken token, Action<CadSourceNode>? converted = null,
        Action<PreliminaryApproximation>? observeApproximation = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(decisions);
        if (token.IsCancellationRequested)
            return Terminal(CadSectionImportStatus.Cancelled, CadSectionImportIssue.Cancelled);
        if (session.Parameters is not { } parameters)
            return Terminal(CadSectionImportStatus.DecisionRequired, CadSectionImportIssue.MissingParameters);
        bool repairsRequested = !decisions.Merges.IsDefaultOrEmpty || !decisions.GapCloses.IsDefaultOrEmpty ||
            !decisions.QuarterArcRepairs.IsDefaultOrEmpty || decisions.Connections is not null;
        if ((repairsRequested || decisions.Revision.HasValue) && decisions.Revision != session.Revision)
            return Terminal(CadSectionImportStatus.DecisionRequired, CadSectionImportIssue.StaleDecisionRevision);

        decisions.AutomaticPreparation?.Progress?.Report(CadImportPhase.Analyze);
        session = session.Near(decisions.SelectedElements, token);
        var candidate = CandidateRun.Run(session, decisions, budget, token, previewGraph: false);
        if (candidate.Status != CadSourceTopologyStatus.Analyzed)
            return candidate.Status switch
            {
                CadSourceTopologyStatus.Cancelled => Terminal(CadSectionImportStatus.Cancelled, CadSectionImportIssue.Cancelled),
                CadSourceTopologyStatus.ResourceFailure => Terminal(CadSectionImportStatus.ResourceFailure, CadSectionImportIssue.ResourceLimit),
                CadSourceTopologyStatus.Blocked => WithCandidate(CadSectionImportStatus.Blocked,
                    new(CadSectionImportIssue.CandidateBlocked)),
                _ => WithCandidate(CadSectionImportStatus.DecisionRequired, new(candidate.DecisionPending ? CadSectionImportIssue.PreparationApprovalRequired :
                        CadSectionImportIssue.CandidateUnresolved)),
            };
        if (decisions.OuterBoundarySource is { } outer &&
            !candidate.Chains.Any(chain => chain.Steps.Any(step => step.Curve == outer)))
            return WithCandidate(CadSectionImportStatus.DecisionRequired, new(CadSectionImportIssue.StaleMaterialSelection, outer));
        if (repairsRequested && decisions.Connections is null &&
            (decisions.RepairLimitMeters is not { } cap || !double.IsFinite(cap) || cap <= 0))
            return WithCandidate(CadSectionImportStatus.DecisionRequired, new(CadSectionImportIssue.RepairLimitRequired));
        decisions.AutomaticPreparation?.Progress?.Report(CadImportPhase.Conversion);
        SectionImportRun Create(bool keepRoundedArcs) => new(candidate, decisions, parameters.ContourToleranceMeters,
            budget - session.Placement.Charged - candidate.Charged, token, converted, keepRoundedArcs)
        {
            observeApproximation = observeApproximation,
        };
        try
        {
            var run = Create(keepRoundedArcs: true);
            try
            {
                return run.Derive(session.Placement);
            }
            catch (Refusal refusal) when (run.keptRoundedArcs && refusal.Finding.Issue != CadSectionImportIssue.ResourceLimit)
            {
                // The arcs cannot be proved as they are. Their certified approximation decides, and its refusal is final.
                return Create(keepRoundedArcs: false).Derive(session.Placement);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Terminal(CadSectionImportStatus.Cancelled, CadSectionImportIssue.Cancelled);
        }
        catch (Refusal refusal)
        {
            return refusal.Finding.Issue == CadSectionImportIssue.ResourceLimit
                ? Terminal(CadSectionImportStatus.ResourceFailure, CadSectionImportIssue.ResourceLimit)
                : WithCandidate(CadSectionImportStatus.Blocked, refusal.Finding);
        }
        catch (CurveRefusal refusal)
        {
            return new()
            {
                Status = CadSectionImportStatus.Blocked, Candidate = candidate,
                Findings = [new(CadSectionImportIssue.CurveDerivationRefused)],
                CurveDiagnostics = [new(refusal.Issue, null, refusal.Message)],
            };
        }

        CadSectionImportResult WithCandidate(CadSectionImportStatus status, CadSectionImportFinding finding) =>
            new() { Status = status, Candidate = candidate, Findings = [finding] };
    }

    private static CadSectionImportResult Terminal(CadSectionImportStatus status, CadSectionImportIssue issue) =>
        new() { Status = status, Findings = [new(issue)] };

    private void Check() => token.ThrowIfCancellationRequested();

    private void Charge(long bytes)
    {
        if (bytes > budget - charged)
            throw new Refusal(CadSectionImportIssue.ResourceLimit);
        charged += bytes;
    }

    private CadSectionImportResult Derive(CadPlacementResult placement)
    {
        var ids = ImmutableHashSet.CreateBuilder<ImportEntityId>();
        foreach (var chain in candidate.Chains)
        foreach (var step in chain.Steps)
        {
            Check();
            Charge(128); // selection index, including immutable publication
            if (step.Curve is { } id)
                ids.Add(id);
        }

        foreach (var curve in placement.Curves)
        {
            Check();
            if (!ids.Contains(curve.Id))
                continue;
            Charge(112);
            analytic.Add(curve.Id, curve);
        }
        foreach (var gap in candidate.GapEdges)
        {
            Check();
            Charge(160);
            gaps.Add(gap.Id, gap);
            CheckRepairBound(gap.LengthBound);
        }
        foreach (var merge in candidate.Merges.Concat(candidate.ApproximateMerges))
        {
            Check();
            Charge(96);
            moved.Add(merge.Decision.Moved);
            CheckRepairBound(merge.DisplacementBound, merge.Decision.Moved.Segment);
        }
        PrepareQuarterOutput();
        foreach (var node in candidate.Nodes)
        {
            Check();
            var (point, error) = QuarterOutputPoint(node);
            var joint = new Joint(AddPoint(point), node.Point, error);
            converted?.Invoke(node);
            foreach (var id in node.Endpoints)
            {
                Check();
                Charge(160);
                joints.Add(id, joint);
            }
            conversionBound = Math.Max(conversionBound, error);
        }

        PrepareCircularOutput();
        foreach (var id in ids.Order(new SourceTopologyRun.SourceIdOrder()))
        {
            Check();
            if (exactSegments.ContainsKey(id))
                continue;
            if (!polygonalCircles.Contains(id) &&
                analytic.GetValueOrDefault(id) is (PlacedLine or PlacedConic { CircleRadius: not null }))
            {
                Charge(160);
                exactSegments.Add(id, ExactSegment(analytic[id]));
            }
            else if (analytic.GetValueOrDefault(id) is PlacedConic conic)
            {
                var shape = conic.Shape;
                Reserve(id, Magnitudes(shape.Center - frame.Origin) + Magnitudes(shape.U) + Magnitudes(shape.V));
            }
        }

        foreach (var entity in placement.Entities)
        {
            Check();
            if (!ids.Contains(entity.Id) || entity.Source.Geometry is not RawSpline spline)
                continue;
            BoundedVector bounds = default;
            foreach (var point in spline.ControlPoints)
            {
                Check();
                var local = Magnitudes(entity.Placement.Point(BoundedVector.Exact(point)) - frame.Origin);
                bounds = new(Math.Max(bounds.X.Value, Up(local.X)), Math.Max(bounds.Y.Value, Up(local.Y)),
                    Math.Max(bounds.Z.Value, Up(local.Z)));
            }
            Reserve(entity.Id, bounds);
        }

        // Conversion reserves are computed before approximation. No subsequent stage can consume them twice.
        double approximationReserve = 0;
        if (polygonalCircles.Count != 0 || !candidate.ApproximateMerges.IsEmpty)
        {
            foreach (var merge in candidate.Merges.Concat(candidate.ApproximateMerges))
            {
                Check();
                double bound;
                if (polygonalCircles.Contains(merge.Decision.Moved.Segment))
                {
                    // Conic subdivision already accounts for evaluating its source endpoint.
                    // Only the displacement of the retained sample is additional.
                    double movement = CandidateRun.DistanceUpper(Exact(merge.Target) - Exact(merge.Original));
                    bound = Up((Dyadic)movement * scale);
                }
                else
                    bound = Up((Dyadic)merge.DisplacementBound * scale);
                approximationReserve = Math.Max(approximationReserve, bound);
            }
            repairBound = decisions.AutomaticPreparation is null ? approximationReserve : Math.Max(repairBound, approximationReserve);
        }
        repairBound = Math.Max(repairBound, refitBound);
        double repairReserve = Math.Max(refitBound, decisions.AutomaticPreparation is null ? approximationReserve : repairBound);
        double drawingTolerance = DrawingTolerance(tolerance, Bounded.Add(Bounded.Add(conversionBound, repairReserve), candidate.ExperimentalPlane?.ProjectionBoundMeters ?? 0), scale);
        // A perforated section subtracts the moments of its individual boundaries. Allocate
        // half the available chord error to each side of a wall, and half of that to the
        // boundary being sampled rather than its possible counterpart. This reserves accuracy
        // for independent section-property qualification, without changing the physical limit.
        if (candidate.Chains.Length > 1 && envelopes.Count > 0)
        {
            drawingTolerance = Math.ScaleB(drawingTolerance, -2);
            if (drawingTolerance == 0)
                throw new Refusal(CadSectionImportIssue.ToleranceUnrepresentable);
        }
        var limits = CurveDerivationLimits.Default with { Budget = Math.Min(budget - charged, CurveDerivationLimits.Default.Budget) };
        var preparedSplines = new Dictionary<ImportEntityId, CadSourceCurve>();
        foreach (var curve in candidate.Source!.Curves)
        {
            Check();
            if (curve.PreparedSpline is not null && ids.Contains(curve.Id))
            {
                Charge(96);
                preparedSplines.Add(curve.Id, curve);
            }
        }
        var derivation = CurveDerivationRun.Run(placement, drawingTolerance, limits, token, ids.ToImmutable(), preparedSplines, polygonalCircles);
        if (derivation.Status == CadCurveDerivationStatus.Cancelled)
            return Terminal(CadSectionImportStatus.Cancelled, CadSectionImportIssue.Cancelled);
        if (derivation.Status == CadCurveDerivationStatus.Failed)
            return Terminal(CadSectionImportStatus.ResourceFailure, CadSectionImportIssue.ResourceLimit);
        if (derivation.Status != CadCurveDerivationStatus.Complete)
            return new()
            {
                Status = CadSectionImportStatus.Blocked, Candidate = candidate, CurveDiagnostics = derivation.Diagnostics,
                Findings = [new(CadSectionImportIssue.CurveDerivationRefused)],
            };
        Charge(derivation.Charged);
        double stage5Bound = 0;
        foreach (var approximation in derivation.Approximations)
        {
            Check();
            Charge(112);
            approximations.Add(approximation.Id, approximation);
            foreach (var segment in approximation.Segments)
            {
                Check();
                stage5Bound = Math.Max(stage5Bound, Up((Dyadic)segment.MaxDeviation * scale));
            }
        }

        var rings = new List<Ring>();
        foreach (var chain in candidate.Chains)
        {
            Check();
            var segments = ImmutableArray.CreateBuilder<CadMeterSegment>();
            var sources = ImmutableArray.CreateBuilder<ImportEntityId>();
            Charge(144);
            foreach (var step in chain.Steps)
            {
                Check();
                if (step.Curve is { } id)
                {
                    Charge(48);
                    sources.Add(id);
                    if (approximations.TryGetValue(id, out var approximation))
                        AppendApproximation(approximation, step.Reversed, segments);
                    else
                        Add(step.Reversed ? Reverse(exactSegments[id]) : exactSegments[id]);
                }
                else if (step.Gap is { } gapId)
                {
                    var gap = gaps[gapId];
                    var line = new CadMeterSegment(joints[gap.Id.First].Id, joints[gap.Id.Second].Id, null, null, gapId);
                    Add(step.Reversed ? Reverse(line) : line);
                }
            }
            rings.Add(new(new(segments.ToImmutable()), sources.ToImmutable()));

            void Add(CadMeterSegment segment)
            {
                Charge(144);
                segments.Add(segment);
            }
        }

        observeApproximation?.Invoke(new(rings.Sum(ring => ring.Geometry.Segments.Length),
            rings.Sum(ring => ring.Geometry.Segments.Count(segment => segment.Arc.HasValue)),
            sourceHulls.Count, polygonalCircles.Count, stage5Bound, conversionBound));
        decisions.AutomaticPreparation?.Progress?.Report(CadImportPhase.Topology);
        var (regions, outer, holes, finding) = SelectRegion(rings);
        double total = Bounded.Add(Math.Max(Up((Dyadic)stage5Bound + conversionBound + repairReserve), refinementBound),
            candidate.ExperimentalPlane?.ProjectionBoundMeters ?? 0);
        if (!double.IsFinite(total) || total > tolerance)
            throw new Refusal(CadSectionImportIssue.InsufficientPrecision);
        Check();
        if (finding is not null)
            return new()
            {
                Status = CadSectionImportStatus.DecisionRequired, Candidate = candidate, Regions = regions, Findings = [finding],
                EstimatedChargedBytes = placement.Charged + candidate.Charged + charged,
            };

        double normalizationBound = 0;
        foreach (var n in candidate.Normalizations)
        {
            Check();
            normalizationBound = Math.Max(normalizationBound,
                Up((Dyadic)Math.Max(n.FirstDisplacementBound, n.SecondDisplacementBound) * scale));
        }
        if (!double.IsFinite(normalizationBound))
            throw new Refusal(CadSectionImportIssue.InsufficientPrecision);

        var outerRing = rings[outer].Geometry;
        var holeRings = holes.Select(h => rings[h].Geometry).ToArray();
        int approximationCount = outerRing.Segments.Count(sourceHulls.ContainsKey) +
            holeRings.Sum(hole => hole.Segments.Count(sourceHulls.ContainsKey));
        var summary = new CadSectionImportSummary(tolerance, stage5Bound, conversionBound, total,
            candidate.Normalizations.Length, normalizationBound, candidate.Merges.Length + candidate.ApproximateMerges.Length, candidate.GapEdges.Length, approximationCount)
        {
            RepairBoundMeters = repairBound,
            QuarterArcRepairCount = candidate.QuarterArcRepairs.Length,
            PolygonalContourCount = (HasPolygonalCircle(outerRing) ? 1 : 0) + holeRings.Count(HasPolygonalCircle),
            TopologyRefinementBoundMeters = refinementBound,
        };
        bool HasPolygonalCircle(CadMeterRing ring) =>
            ring.Segments.Any(segment => segment.Source is { } id && polygonalCircles.Contains(id));
        var snapshot = CompactSnapshot(outerRing, holeRings, summary);
        Check();
        return new()
        {
            Status = CadSectionImportStatus.Verified, Candidate = candidate, Regions = regions, Snapshot = snapshot,
            EstimatedChargedBytes = placement.Charged + candidate.Charged + charged,
        };
    }

    private void PrepareCircularOutput()
    {
        bool selectiveApproximation = decisions.ExperimentalSelectiveArcApproximation;
        if (!selectiveApproximation && !approximateConnections)
            return;
        var affected = new HashSet<ImportEntityId>();
        var requiresPolygon = new HashSet<ImportEntityId>();
        var confirmedJoints = new HashSet<CadMeterPointId>();
        foreach (var proposal in approximateConnections ? candidate.AppliedConnections : [])
        {
            Check();
            if (!joints.TryGetValue(proposal.First, out var joint))
                continue;
            Charge(192);
            affected.Add(proposal.First.Segment);
            affected.Add(proposal.Second.Segment);
            confirmedJoints.Add(joint.Id);
            if (proposal.Kind == CadConnectionKind.Approximation)
                requiresPolygon.Add(proposal.Merge.Moved.Segment);
        }
        foreach (var normalization in approximateConnections ? candidate.Normalizations : [])
        {
            Check();
            if (joints.TryGetValue(normalization.First, out var joint))
            {
                Charge(48);
                confirmedJoints.Add(joint.Id);
            }
        }

        foreach (var chain in candidate.Chains)
        {
            Check();
            if (!chain.Steps.Any(step => step.Curve is { } id && analytic.GetValueOrDefault(id) is PlacedConic { CircleRadius: not null }) ||
                !selectiveApproximation && !chain.Steps.Any(step => step.Curve is { } id && affected.Contains(id)))
                continue;
            Charge(128L * chain.Steps.Length);
            var ids = chain.Steps.Where(step => step.Curve.HasValue).Select(step => step.Curve!.Value).ToHashSet();
            var circles = ids.Where(id => analytic.GetValueOrDefault(id) is PlacedConic { CircleRadius: not null })
                .Order(new SourceTopologyRun.SourceIdOrder()).ToArray();
            if (circles.Length == 0)
                continue;

            bool polygon = ids.Overlaps(requiresPolygon);
            if (polygon && keepRoundedArcs)
            {
                refittable.UnionWith(circles.Where(requiresPolygon.Contains));
                keptRoundedArcs = true;
                polygon = false;
            }
            if (!polygon)
            {
                double before = conversionBound, refitBefore = refitBound;
                try
                {
                    foreach (var id in circles)
                    {
                        Check();
                        Charge(160);
                        exactSegments.Add(id, ExactSegment(analytic[id]));
                    }
                    // Without rounded arcs, an exact arc-to-arc joint must survive conversion on both circle supports.
                    for (int i = 0; !keepRoundedArcs && i < chain.Steps.Length; i++)
                    {
                        Check();
                        var step = chain.Steps[i];
                        var previous = chain.Steps[(i + chain.Steps.Length - 1) % chain.Steps.Length];
                        if (step.Curve is not { } rightId || previous.Curve is not { } leftId ||
                            !exactSegments.TryGetValue(rightId, out var current) ||
                            !exactSegments.TryGetValue(leftId, out var prior) ||
                            current.Arc is not { } right || prior.Arc is not { } left)
                            continue;
                        var point = points[(step.Reversed ? current.End : current.Start).Value];
                        if (SharedArcPointRepresentable(point, left, right))
                            continue;
                        polygon = true;
                        break;
                    }
                    if (polygon)
                        conversionBound = before;
                }
                catch (Refusal refusal) when (refusal.RadialRepresentation)
                {
                    polygon = true;
                    conversionBound = before;
                    refitBound = refitBefore;
                }
            }
            if (!polygon)
                continue;
            foreach (var id in circles)
            {
                Check();
                exactSegments.Remove(id);
                polygonalCircles.Add(id);
            }
            foreach (var id in ids)
            {
                Check();
                foreach (var endpoint in (ReadOnlySpan<ImportEndpoint>)[ImportEndpoint.Start, ImportEndpoint.End])
                {
                    if (!joints.TryGetValue(new(id, endpoint), out var joint))
                        continue;
                    Charge(96);
                    polygonalJoints.TryAdd(joint.Id, joint.Placed);
                    if (confirmedJoints.Contains(joint.Id))
                        repairedJoints.Add(joint.Id);
                }
            }
        }
    }

    private void CheckRepairBound(double drawingUnits, ImportEntityId? subject = null)
    {
        double metres = double.IsFinite(drawingUnits) ? Up((Dyadic)drawingUnits * scale) : double.PositiveInfinity;
        if (!WithinRepairLimit(metres))
            throw new Refusal(CadSectionImportIssue.RepairLimitExceeded, subject);
        repairBound = Math.Max(repairBound, metres);
    }

    private bool WithinRepairLimit(double metres) => double.IsFinite(metres) && metres <= repairLimit!.Value;

    private static double? RepairLimit(CadContourCandidateResult candidate, CadImportDecisions decisions)
    {
        if (decisions.AutomaticPreparation is not { } automatic)
            return decisions.Connections is null ? decisions.RepairLimitMeters : decisions.ConnectionToleranceMeters;
        if (candidate.AppliedConnections.IsEmpty)
            return decisions.RepairLimitMeters is { } limit ? Math.Min(limit, automatic.Tolerances.ConnectionMeters) : null;
        // Without a decision on a larger repair, no point of a refitted arc may move further than an unattended repair.
        double tolerance = candidate.ConnectionProposals!.ToleranceMeters;
        return candidate.AppliedConnections.All(connection => connection.Unattended)
            ? Math.Min(tolerance, CadPreparationTolerances.UnattendedRepairMeters) : tolerance;
    }

    private CadSectionSnapshot CompactSnapshot(CadMeterRing outer, IEnumerable<CadMeterRing> holes, CadSectionImportSummary summary)
    {
        var ids = new Dictionary<CadMeterPointId, CadMeterPointId>();
        var output = ImmutableArray.CreateBuilder<CadMeterPoint>();
        var boundary = Copy(outer);
        ImmutableArray<CadMeterRing> copiedHoles = [.. holes.Select(Copy)];
        return new(output.ToImmutable(), boundary, copiedHoles, summary);

        CadMeterRing Copy(CadMeterRing input)
        {
            var segments = ImmutableArray.CreateBuilder<CadMeterSegment>();
            foreach (var segment in input.Segments)
            {
                Check();
                Charge(144);
                segments.Add(segment with { Start = Remap(segment.Start), End = Remap(segment.End) });
            }
            return new(segments.ToImmutable());
        }

        CadMeterPointId Remap(CadMeterPointId id)
        {
            if (ids.TryGetValue(id, out var next))
                return next;
            Charge(112);
            next = new(output.Count);
            output.Add(points[id.Value]);
            ids.Add(id, next);
            return next;
        }
    }

    private void Reserve(ImportEntityId id, BoundedVector magnitude)
    {
        Charge(160);
        var limits = new BoundedVector(Expand(Up(magnitude.X)), Expand(Up(magnitude.Y)), Expand(Up(magnitude.Z)));
        if (!limits.IsFinite)
            throw new Refusal(CadSectionImportIssue.InsufficientPrecision, id);
        envelopes.Add(id, limits);
        conversionBound = Math.Max(conversionBound,
            Bounded.Add(ErrorFor(limits, frame.Basis.X), ErrorFor(limits, frame.Basis.Y)));

        // Include subtraction roundoff and allow exact endpoints lying on the enclosure.
        static double Expand(double value) => value == 0 ? 0 : Math.BitIncrement(Math.BitIncrement(value));
    }

    private double ErrorFor(BoundedVector limits, BoundedVector axis)
    {
        // Magnitude and error are propagated separately. All sums/products in this bound round upwards.
        var x = Term(limits.X.Value, axis.X, frame.Origin.X.Error);
        var y = Term(limits.Y.Value, axis.Y, frame.Origin.Y.Error);
        var z = Term(limits.Z.Value, axis.Z, frame.Origin.Z.Error);
        double xy = Bounded.Add(x.Magnitude, y.Magnitude);
        double xyz = Bounded.Add(Bounded.Add(xy, Rounding(xy)), z.Magnitude);
        double error = Bounded.Add(Bounded.Add(x.Error, y.Error), z.Error);
        error = Bounded.Add(error, Bounded.Add(Rounding(xy), Rounding(xyz)));
        double scaled = Bounded.Multiply(Bounded.Add(xyz, Rounding(xyz)), scale);
        return Bounded.Add(Bounded.Multiply(error, scale), Rounding(scaled));

        static (double Magnitude, double Error) Term(double limit, Bounded coefficient, double originError)
        {
            double coeff = Bounded.Add(Math.Abs(coefficient.Value), coefficient.Error);
            double subtraction = Bounded.Add(originError, Rounding(limit));
            double multiply = Bounded.Multiply(Bounded.Add(limit, subtraction), coeff);
            double error = Bounded.Add(Bounded.Multiply(limit, coefficient.Error), Bounded.Multiply(subtraction, coeff));
            return (Bounded.Add(multiply, Rounding(multiply)), Bounded.Add(error, Rounding(multiply)));
        }

        static double Rounding(double value) => value == 0 ? 0 :
            Bounded.Add(Bounded.Multiply(value, Bounded.UnitRoundoff), double.Epsilon);
    }

    private static double DrawingTolerance(double requested, double conversion, double factor)
    {
        if (!double.IsFinite(conversion))
            throw new Refusal(CadSectionImportIssue.ToleranceUnrepresentable);
        Dyadic available = (Dyadic)requested - conversion;
        if (available.Sign <= 0)
            throw new Refusal(CadSectionImportIssue.ToleranceUnrepresentable);
        int numeratorExponent = available.Order, denominatorExponent = Math.ILogB(factor);
        double quotient = Math.ScaleB(available.ToDouble(-numeratorExponent) / Math.ScaleB(factor, -denominatorExponent),
            numeratorExponent - denominatorExponent);
        // The dyadic conversion, division and subnormal rescaling may each round upwards.
        for (int i = 0; i < 4 && quotient > 0 && double.IsFinite(quotient); i++)
        {
            if (!((Dyadic)quotient * factor).Exceeds(available))
                return quotient;
            quotient = Math.BitDecrement(quotient);
        }
        throw new Refusal(CadSectionImportIssue.ToleranceUnrepresentable);
    }

    private void AppendApproximation(CadCurveApproximation approximation, bool reversed,
        ImmutableArray<CadMeterSegment>.Builder segments)
    {
        var bounds = envelopes[approximation.Id];
        CadMeterPointId first = default, previous = default;
        for (int order = 0; order < approximation.Nodes.Length; order++)
        {
            Check();
            int i = reversed ? approximation.Nodes.Length - 1 - order : order;
            CadMeterPointId next;
            bool end = i == 0 || i == approximation.Nodes.Length - 1;
            if (end && !approximation.IsClosed)
            {
                var joint = joints[new(approximation.Id, i == 0 ? ImportEndpoint.Start : ImportEndpoint.End)];
                if (joint.Placed != approximation.Nodes[i] &&
                    !(polygonalCircles.Contains(approximation.Id) && repairedJoints.Contains(joint.Id)))
                    throw new Refusal(CadSectionImportIssue.InsufficientPrecision, approximation.Id);
                next = joint.Id;
            }
            else if (approximation.IsClosed && order == approximation.Nodes.Length - 1)
                next = first;
            else
            {
                var point = Exact(approximation.Nodes[i]);
                var offset = point - Exact(frame.Origin.Point);
                if (Up(Magnitudes(offset).X) > bounds.X.Value || Up(Magnitudes(offset).Y) > bounds.Y.Value ||
                    Up(Magnitudes(offset).Z) > bounds.Z.Value)
                    throw new Refusal(CadSectionImportIssue.InsufficientPrecision, approximation.Id);
                var (meter, error) = Project(point);
                conversionBound = Math.Max(conversionBound, error);
                next = AddPoint(meter);
            }
            if (order != 0)
            {
                Charge(144);
                var segment = new CadMeterSegment(previous, next, null, approximation.Id, null);
                var hull = approximation.Hulls[reversed ? i : i - 1];
                Charge(96L + (reversed ? 64L * hull.Length : 0));
                sourceHulls.Add(segment, reversed ? [.. hull.Reverse()] : hull);
                segments.Add(segment);
            }
            else
                first = next;
            previous = next;
        }
    }

    private (CadMeterPoint Point, double Error) Project(BoundedVector point)
    {
        var projection = frame.Position(point);
        var x = projection.X * scale;
        var y = projection.Y * scale;
        if (!x.IsFinite || !y.IsFinite)
            throw new Refusal(CadSectionImportIssue.InsufficientPrecision);
        return (new(x.Value, y.Value), Bounded.Add(x.Error, y.Error));
    }

    private CadMeterPointId AddPoint(CadMeterPoint point)
    {
        Charge(64);
        var id = new CadMeterPointId(points.Count);
        points.Add(point);
        return id;
    }

    private static BoundedVector Exact(PlacedPoint point) => new(point.X, point.Y, point.Z);
    private static BoundedVector Magnitudes(BoundedVector point) => new(Up(point.X), Up(point.Y), Up(point.Z));
    private static double Up(Bounded value) => Bounded.Add(Math.Abs(value.Value), value.Error);
    private static double Up(Dyadic value)
    {
        double rounded = value.ToDouble();
        return double.IsFinite(rounded) && value.Exceeds(rounded) ? Math.BitIncrement(rounded) : rounded;
    }

    private static CadMeterSegment Reverse(CadMeterSegment segment) => segment with
    {
        Start = segment.End, End = segment.Start,
        Arc = segment.Arc is { } arc ? arc with { Counterclockwise = !arc.Counterclockwise } : null,
    };
}
