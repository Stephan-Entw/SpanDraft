using System.Collections.Immutable;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Units;
using SpanDraft.Solver.Kernel;

namespace SpanDraft.Solver;

internal sealed record InstalledEngineeringExtrema(ResultantMaxima Resultants, ImmutableArray<SegmentBendingStress> Stresses,
    EngineeringAccuracy.StressQuality StressQuality, InstalledEngineeringExtrema.DirectionalZeroFields ZeroFields)
{
    /// <summary>Exact zero proofs for the lateral displacement and the four directional shear and moment fields.</summary>
    internal readonly record struct DirectionalZeroFields(bool ShearY, bool ShearZ, bool MomentY, bool MomentZ, bool DisplacementY = false);
}

/// <summary>
/// Immutable nodal and analytical, piecewise continuous results for the original beam. For
/// <see cref="BeamMechanics.LegacyPlanar"/> (<see cref="BendingMode.PlanarAxis"/>) the scalar members describe the single
/// bending plane and every directional member is null (not modeled). For <see cref="BeamMechanics.GlobalBending"/>
/// (<see cref="BendingMode.InstalledGeometry"/>) the directional members hold both bending directions in global y/z, with
/// geometric and manual sections alike, and the historical scalar members are the vertical aliases: w and Vz, psiZ, My.
/// </summary>
public sealed class BeamSolution
{
    private readonly BendingResult? result;
    private readonly InstalledResult? installed;

    internal BeamSolution(BeamModel beam, BendingResult result)
    {
        Beam = beam;
        BendingMode = BendingMode.PlanarAxis;
        this.result = result;
        var reactions = new Dictionary<(double Position, RestrainedDirections Direction), double>();
        foreach (BendingReaction reaction in result.Reactions)
            if (!reactions.TryAdd((reaction.Position, reaction.Direction), reaction.Output.Value))
                throw new InvalidOperationException("Duplicate kernel reaction at the same position and direction.");

        Nodes = Array.AsReadOnly(result.Stations.Select((station, index) =>
        {
            BendingField field = (station.Position == beam.Length.Meters ? station.Left : station.Right)
                ?? throw new InvalidOperationException("Kernel station is missing its required inward or right field.");
            // The rotation left of a moment release differs from the node's own one; it exists nowhere else.
            double? rotationLeft = station.Jumps.HasFlag(BendingJump.Release) ? station.Left?.Bending[1].Value : null;
            return new BeamNodeResult(index, Length.FromMeters(station.Position), default,
                Displacement.FromMeters(field.Bending[0].Value), field.Bending[1].Value,
                reactions.TryGetValue((station.Position, RestrainedDirections.U), out double rx) ? Force.FromNewtons(rx) : null,
                reactions.TryGetValue((station.Position, RestrainedDirections.W), out double ry) ? Force.FromNewtons(ry) : null,
                reactions.TryGetValue((station.Position, RestrainedDirections.Theta), out double rm) ? Moment.FromNewtonMeters(rm) : null,
                rotationLeft);
        }).ToArray());
        Extrema = new BeamExtrema(result.Extrema);
        // Consumers pair SegmentExtrema[i] with Beam.Segments[i] by index, so the kernel must emit exactly one per segment.
        if (result.SectionExtrema.Length != beam.Segments.Count)
            throw new InvalidOperationException("The kernel must report one extrema set per beam segment.");
        SegmentExtrema = Array.AsReadOnly(result.SectionExtrema.Select(extrema => new BeamExtrema(extrema)).ToArray());
    }

    internal BeamSolution(BeamModel beam, InstalledResult result)
    {
        Beam = beam;
        BendingMode = BendingMode.InstalledGeometry;
        installed = result;
        // Station positions are +0 or normal (the station distance exceeds lambda), so native key equality is exact.
        var reactions = new Dictionary<(double Position, CoupledReactionKind Kind), double>();
        foreach (CoupledReaction reaction in result.Reactions)
            if (!reactions.TryAdd((reaction.Position, reaction.Kind), reaction.Output.Value))
                throw new InvalidOperationException("Duplicate kernel reaction at the same position and direction.");

        Nodes = Array.AsReadOnly(result.Stations.Select((station, index) =>
        {
            CoupledOutputField field = (ExactOrder.Equal(station.Position, beam.Length.Meters) ? station.Left : station.Right)
                ?? throw new InvalidOperationException("Kernel station is missing its required inward or right field.");
            // A release frees psiZ only; its left limit exists nowhere else.
            double? slopeLeftZ = station.Jumps.HasFlag(BendingJump.Release)
                ? station.Left?[CoupledComponent.PsiZ].Value : null;
            Force? ForceAt(CoupledReactionKind kind) => reactions.TryGetValue((station.Position, kind), out double value)
                ? Force.FromNewtons(value) : null;
            Moment? MomentAt(CoupledReactionKind kind) => reactions.TryGetValue((station.Position, kind), out double value)
                ? Moment.FromNewtonMeters(value) : null;
            return new BeamNodeResult(index, Length.FromMeters(station.Position), field, slopeLeftZ,
                ForceAt(CoupledReactionKind.Axial), ForceAt(CoupledReactionKind.ForceY), ForceAt(CoupledReactionKind.ForceZ),
                MomentAt(CoupledReactionKind.MomentY), MomentAt(CoupledReactionKind.MomentZ));
        }).ToArray());
        if (result.SectionExtrema.Length != beam.Segments.Count)
            throw new InvalidOperationException("The kernel must report one extrema set per beam segment.");
        Extrema = new BeamExtrema(result.Extrema.Vertical);
        SegmentExtrema = Array.AsReadOnly(result.SectionExtrema.Select(e => new BeamExtrema(e.Vertical)).ToArray());
        LateralExtrema = new BeamExtrema(result.Extrema.Lateral);
        LateralSegmentExtrema = Array.AsReadOnly(result.SectionExtrema.Select(e => new BeamExtrema(e.Lateral)).ToArray());
    }

    /// <summary>The original beam model, by identity.</summary>
    public BeamModel Beam { get; }

    /// <summary>The bending mode of <see cref="Beam"/>, which decides which members are modeled.</summary>
    public BendingMode BendingMode { get; }

    public IReadOnlyList<BeamNodeResult> Nodes { get; }

    /// <summary>
    /// The extrema of the transverse displacement, shear force and bending moment; for an installed beam the vertical
    /// ones: wz, Vz and My.
    /// </summary>
    public BeamExtrema Extrema { get; }

    /// <summary>
    /// The lateral extrema of an installed beam: its members describe wy, Vy and Mz. Null for a planar beam, whose
    /// lateral fields are not modeled.
    /// </summary>
    public BeamExtrema? LateralExtrema { get; }

    /// <summary>The lateral extrema per segment of an installed beam, paired with <see cref="BeamModel.Segments"/> by index; null for a planar beam.</summary>
    public IReadOnlyList<BeamExtrema>? LateralSegmentExtrema { get; }

    /// <summary>
    /// The extrema within each beam segment, in segment order; exactly one entry per <see cref="BeamModel.Segments"/> item. They are found on the polynomial pieces of the
    /// segment alone: at a segment boundary the inner side is used, so a boundary extremum belongs to both
    /// neighbours with the value of its own side.
    /// </summary>
    public IReadOnlyList<BeamExtrema> SegmentExtrema { get; }

    /// <summary>
    /// The certified maximum of the resultant displacement (wy, wz) of an installed beam, computed on request from the
    /// accepted solution (docs/SOLVER.md#result-fields-and-extrema); null for a planar beam, whose lateral direction is
    /// not modeled. A certificate that cannot be established is a <see cref="BeamSolverException"/>.
    /// </summary>
    internal ResultantMaximum? FindInstalledResultantMaximum()
    {
        if (installed is null)
            return null;
        try
        {
            return ResultantDisplacement.Find(installed);
        }
        catch (NumericalRangeException range)
        {
            throw BeamSolverException.Rejected(range.Cause, range);
        }
        catch (KernelFailureException failure)
        {
            throw BeamSolverException.Rejected(failure.Cause, failure);
        }
    }

    /// <summary>One postprocessing pass for all global norms and segment stresses, sharing the exact event pieces.</summary>
    internal InstalledEngineeringExtrema? FindInstalledEngineeringExtrema()
    {
        if (installed is null)
            return null;
        try
        {
            ImmutableArray<ResultantPiece> pieces = installed.IsUnloaded ? [] : ResultantPieces.Of(installed);
            ResultantMaxima resultants = ResultantDisplacement.FindAll(installed, pieces, engineeringAccuracy: true);
            var (stresses, quality) = InstalledBendingStress.FindForEngineering(installed,
                InstalledBeamModelAdapter.AdaptStressGeometry(Beam), pieces,
                Beam.Segments.Select(s => s.Material.YieldStrength.Pascals).ToArray());
            if (!quality.Accepted)
                throw new KernelFailureException(KernelFailureCause.Gate, "The engineering stress assessment is not accurate enough.");
            bool ProvesZero(ResultantQuantity quantity, bool first) => pieces.All(piece =>
                piece.Coefficients(quantity).All(coefficient =>
                {
                    var interval = first ? coefficient.Y : coefficient.Z;
                    return interval.Low.IsZero && interval.High.IsZero;
                }));
            // The empty piece array denotes the verified unloaded solution. Moment pieces are ordered Mz, My.
            var zeroFields = new InstalledEngineeringExtrema.DirectionalZeroFields(
                ProvesZero(ResultantQuantity.ShearForce, true), ProvesZero(ResultantQuantity.ShearForce, false),
                ProvesZero(ResultantQuantity.BendingMoment, false), ProvesZero(ResultantQuantity.BendingMoment, true),
                ProvesZero(ResultantQuantity.Displacement, true));
            return new(resultants, stresses, quality, zeroFields);
        }
        catch (NumericalRangeException range)
        {
            throw BeamSolverException.Rejected(range.Cause, range);
        }
        catch (KernelFailureException failure)
        {
            throw BeamSolverException.Rejected(failure.Cause, failure);
        }
    }

    /// <summary>
    /// The certified signed bending stress extremes of every segment of an installed beam, computed on request; null for
    /// planar bending (docs/SOLVER.md#result-fields-and-extrema). A refusal gives no partial result.
    /// </summary>
    internal ImmutableArray<SegmentBendingStress>? FindInstalledBendingStress()
    {
        if (installed is null)
            return null;
        try
        {
            return InstalledBendingStress.Find(installed, InstalledBeamModelAdapter.AdaptStressGeometry(Beam));
        }
        catch (NumericalRangeException range)
        {
            throw BeamSolverException.Rejected(range.Cause, range);
        }
        catch (KernelFailureException failure)
        {
            throw BeamSolverException.Rejected(failure.Cause, failure);
        }
    }

    /// <summary>
    /// Evaluates the physical fields at x. At exact nodes w and rotation share the nodal state, except at a
    /// moment release, where the rotation jumps and Left/Right select the one-sided rotation;
    /// Left/Right selects the force and moment limits without averaging. At either beam end both sides select the
    /// existing inward limit. Positions and node comparisons use exact SI values.
    /// </summary>
    public BeamSectionResult EvaluateAt(Length position, EvaluationSide side)
    {
        if (!Enum.IsDefined(side))
            throw new ArgumentOutOfRangeException(nameof(side), side, "Unknown evaluation side.");
        if (position.Meters > Beam.Length.Meters)
            throw new ArgumentOutOfRangeException(nameof(position), position, "Position is outside the beam.");

        FieldSide kernelSide = side == EvaluationSide.Left ? FieldSide.Left : FieldSide.Right;
        if (installed is not null)
            return new BeamSectionResult(position, installed.EvaluateAt(position.Meters, kernelSide));
        BendingField field = result!.EvaluateAt(position.Meters, kernelSide);
        return new BeamSectionResult(position, 0, field.Bending[0].Value, field.Bending[1].Value,
            0, field.Bending[3].Value, field.Bending[2].Value);
    }
}

/// <summary>
/// x and u are positive rightwards, w upwards, rotation and moments counterclockwise.
/// A null reaction denotes a free DOF; a constrained DOF can have a zero reaction. For an installed beam the directional
/// members hold the displacements, slopes and reactions in global y and z, and the historical members are the vertical
/// aliases: <see cref="TransverseDisplacement"/> is wz, <see cref="RotationRadians"/> psiZ, <see cref="ReactionY"/> the
/// vertical (z) force reaction and <see cref="ReactionMoment"/> the moment reaction about y. Every directional member is
/// null for a planar beam, where the other direction is not modeled.
/// </summary>
public sealed class BeamNodeResult
{
    internal BeamNodeResult(int nodeIndex, Length position, CoupledOutputField field, double? slopeLeftZ, Force? reactionX,
        Force? reactionForceY, Force? reactionForceZ, Moment? reactionMomentY, Moment? reactionMomentZ)
        : this(nodeIndex, position, default, Displacement.FromMeters(field[CoupledComponent.Wz].Value),
            field[CoupledComponent.PsiZ].Value, reactionX, reactionForceZ, reactionMomentY, slopeLeftZ)
    {
        DisplacementY = Displacement.FromMeters(field[CoupledComponent.Wy].Value);
        DisplacementZ = TransverseDisplacement;
        SlopeY = field[CoupledComponent.PsiY].Value;
        SlopeZ = RotationRadians;
        SlopeLeftZ = slopeLeftZ;
        ReactionForceY = reactionForceY;
        ReactionForceZ = reactionForceZ;
        ReactionMomentY = reactionMomentY;
        ReactionMomentZ = reactionMomentZ;
    }

    internal BeamNodeResult(int nodeIndex, Length position, Displacement axialDisplacement,
        Displacement transverseDisplacement, double rotationRadians,
        Force? reactionX, Force? reactionY, Moment? reactionMoment, double? rotationLeftRadians = null)
    {
        NodeIndex = nodeIndex;
        Position = position;
        AxialDisplacement = axialDisplacement;
        TransverseDisplacement = transverseDisplacement;
        RotationRadians = rotationRadians;
        ReactionX = reactionX;
        ReactionY = reactionY;
        ReactionMoment = reactionMoment;
        RotationLeftRadians = rotationLeftRadians;
    }

    public int NodeIndex { get; }
    public Length Position { get; }
    public Displacement AxialDisplacement { get; }
    public Displacement TransverseDisplacement { get; }
    /// <summary>
    /// The rotation at the node; at a moment release it is the right-hand limit. Everywhere else both sides agree.
    /// </summary>
    public double RotationRadians { get; }

    /// <summary>
    /// The left-hand rotation limit at a moment release, where the rotation jumps; null at every other node.
    /// </summary>
    public double? RotationLeftRadians { get; }
    public Force? ReactionX { get; }
    public Force? ReactionY { get; }
    public Moment? ReactionMoment { get; }

    /// <summary>The lateral displacement wy of an installed beam; null for a planar beam.</summary>
    public Displacement? DisplacementY { get; }

    /// <summary>The vertical displacement wz of an installed beam; null for a planar beam.</summary>
    public Displacement? DisplacementZ { get; }

    /// <summary>The slope psiY = dwy/dx in radians of an installed beam; it never jumps. Null for a planar beam.</summary>
    public double? SlopeY { get; }

    /// <summary>The slope psiZ = dwz/dx in radians of an installed beam, the right-hand limit at a release; null for a planar beam.</summary>
    public double? SlopeZ { get; }

    /// <summary>The left-hand limit of psiZ at a moment release of an installed beam; null at every other node and for a planar beam.</summary>
    public double? SlopeLeftZ { get; }

    /// <summary>The lateral force reaction of an installed beam where y is bound; otherwise null.</summary>
    public Force? ReactionForceY { get; }

    /// <summary>The vertical force reaction of an installed beam where z is bound; otherwise null.</summary>
    public Force? ReactionForceZ { get; }

    /// <summary>The moment reaction about y (conjugate to psiZ) of an installed beam where psiZ is bound; otherwise null.</summary>
    public Moment? ReactionMomentY { get; }

    /// <summary>The moment reaction about z (conjugate to psiY) of an installed beam where psiY is bound; otherwise null.</summary>
    public Moment? ReactionMomentZ { get; }
}
