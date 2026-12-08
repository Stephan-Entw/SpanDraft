using System.Numerics;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// Checks and normalizes the exact stiffness products used by the selected solve path. Geometric principal moments
/// and directions must be valid in either path. Length, station, load and spring checks share the same rules.
/// </summary>
internal static class InstalledRange
{
    private const long ProductExponent = 2L * UnitExponent;

    /// <summary>The stored operands of the required stiffnesses of one section: E and its known second moments.</summary>
    private readonly record struct KnownStiffness(double E, double[] Moments, InstalledSection? Installed)
    {
        internal static KnownStiffness Of(InstalledSection section, bool verticalOnly) => new(section.E,
            verticalOnly ? [InstalledClassification.VerticalSecondMoment(section)] : [section.I1, section.I2], section);

        // A manual section has one required stiffness; neither a lateral one nor the unselected axis is checked.
        internal static KnownStiffness Of(CompatibleSection section) => section is DecoupledGeometrySection geometry
            ? Of(geometry.Geometry, verticalOnly: true) : new(section.E, [section.VerticalSecondMoment], null);

        internal BigInteger[] Products()
        {
            double e = E;
            return [.. Moments.Select(i => ExactUnits(e) * ExactUnits(i))];
        }
    }

    /// <summary>Returns k.</summary>
    internal static int CheckSections(IReadOnlyList<InstalledSection> sections, bool verticalOnly = false) =>
        CheckStiffnesses([.. sections.Select(section => KnownStiffness.Of(section, verticalOnly))]);

    /// <summary>Returns the normalization exponent of the active vertical products of a mixed or manual beam.</summary>
    internal static int CheckKnownSections(IReadOnlyList<CompatibleSection> sections) =>
        CheckStiffnesses([.. sections.Select(KnownStiffness.Of)]);

    private static int CheckStiffnesses(KnownStiffness[] sections)
    {
        if (sections.Length == 0)
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "An installed beam needs sections.");
        BigInteger lower = ExactUnits(Lambda) << -UnitExponent, upper = ExactUnits(double.MaxValue) << -UnitExponent;
        BigInteger largest = BigInteger.Zero;
        foreach (KnownStiffness section in sections)
        {
            static bool PositiveFinite(double value) => IsPositive(value) && IsFinite(value);
            if (!PositiveFinite(section.E) || !section.Moments.All(PositiveFinite) ||
                section.Installed is { } geometry && (!PositiveFinite(geometry.I1) || !PositiveFinite(geometry.I2)))
                throw new NumericalRangeException("E and the principal moments must be positive finite values.");
            if (section.Installed is { } installed && (!IsFinite(installed.DirectionY) || !IsFinite(installed.DirectionZ) ||
                IsZero(installed.DirectionY) && IsZero(installed.DirectionZ)))
                throw new NumericalRangeException("The principal direction must be finite and nonzero.");
            foreach (BigInteger stiffness in section.Products())
            {
                if (stiffness < lower || stiffness > upper)
                    throw new NumericalRangeException("An exact principal stiffness is outside the normal range.");
                if (stiffness > largest)
                    largest = stiffness;
            }
        }
        int k = checked(ExactExponent(largest, BigInteger.One) + (int)ProductExponent);
        foreach (KnownStiffness section in sections)
            foreach (BigInteger stiffness in section.Products())
                ExactRange.RoundInRange(stiffness, BigInteger.One, ProductExponent - k, "normalized principal stiffness");
        return k;
    }

    /// <summary>Checks the full principal stiffness data, or only active products for scalar vertical bending.</summary>
    internal static InstalledScaling Check(InstalledMechanicalInput input, StationModel stations, bool verticalOnly = false) =>
        Check(input, stations, () => CheckSections(input.Sections, verticalOnly));

    /// <summary>The same checks for a beam with manual sections, with the known-data stiffness preflight.</summary>
    internal static InstalledScaling Check(ManualCompatibleInput input, StationModel stations) =>
        Check(input, stations, () => CheckKnownSections(input.Sections));

    private static InstalledScaling Check(RegularInput input, StationModel stations, Func<int> stiffnessExponent)
    {
        BendingPreparation.CheckInput(input.Length);
        foreach (SectionSpan section in input.Spans)
        {
            BendingPreparation.CheckInput(section.Start);
            BendingPreparation.CheckInput(section.End);
        }
        if (!IsPositive(input.Length) || !IsNormal(input.Length))
            throw new NumericalRangeException("The length must be a positive normal reference scale.");
        int k = stiffnessExponent();
        MechanicalPrimitives primitives = input.Primitives;
        foreach (RigidRestraint restraint in primitives.Restraints)
            BendingPreparation.CheckInput(restraint.Position);
        foreach (ElasticRestraint elastic in primitives.ElasticRestraints)
        {
            BendingPreparation.CheckInput(elastic.Position);
            BendingPreparation.CheckInput(elastic.TranslationalStiffness);
            BendingPreparation.CheckInput(elastic.RotationalStiffness);
        }
        foreach (InternalMomentRelease release in primitives.MomentReleases)
            BendingPreparation.CheckInput(release.Position);
        foreach (TransversePointForce force in primitives.PointForces)
        {
            BendingPreparation.CheckInput(force.Position);
            BendingPreparation.CheckInput(force.Newtons);
        }
        foreach (AppliedPointMoment moment in primitives.PointMoments)
        {
            BendingPreparation.CheckInput(moment.Position);
            BendingPreparation.CheckInput(moment.NewtonMeters);
        }
        foreach (TransverseLineLoad load in primitives.LineLoads)
        {
            BendingPreparation.CheckInput(load.Start);
            BendingPreparation.CheckInput(load.End);
            BendingPreparation.CheckInput(load.StartNewtonsPerMeter);
            BendingPreparation.CheckInput(load.EndNewtonsPerMeter);
        }

        int l = PowerOfTwoExponent(input.Length);
        if (input.Length < ScaleByPowerOfTwo(1, -968))
            throw new NumericalRangeException("Beam length is below the contract range.");
        bool unloaded = primitives.IsUnloaded;
        ExcitationBounds excitation = unloaded ? default : BendingExcitation.Excitation(input.Length, primitives);
        InstalledScaling scaling;
        try
        {
            checked
            {
                int f = unloaded ? 0 : excitation.Exponent + 2 * l - k;
                scaling = new(l, k, f, [l + f, f, k - l + f, k - 2 * l + f], 2 * l - k - f, l - k - f, 3 * l - k - f,
                    unloaded, excitation);
            }
        }
        catch (OverflowException)
        {
            throw new NumericalRangeException("The normalization exponents exceed the integer range.");
        }

        foreach (TransversePointForce force in primitives.PointForces)
            BendingPreparation.CheckScaled(force.Newtons, scaling.ForceExponent);
        foreach (AppliedPointMoment moment in primitives.PointMoments)
            BendingPreparation.CheckScaled(moment.NewtonMeters, scaling.MomentExponent);
        foreach (TransverseLineLoad load in primitives.LineLoads)
        {
            BendingPreparation.CheckScaled(load.StartNewtonsPerMeter, scaling.LineLoadExponent);
            BendingPreparation.CheckScaled(load.EndNewtonsPerMeter, scaling.LineLoadExponent);
        }
        // The legacy width and station-distance rules with gradual subtraction (DEV-96 plan, R3).
        foreach (TransverseLineLoad load in primitives.LineLoads)
            if (ScaleByPowerOfTwo(GradualArithmetic.Subtract(load.End, load.Start), -l) < ScaleByPowerOfTwo(1, -969))
                throw new NumericalRangeException("The normalized distributed load length is too small.");
        for (int i = 1; i < stations.MechanicalStations.Length; i++)
            if (ExactOrder.LessOrEqual(GradualArithmetic.Subtract(stations.MechanicalStations[i].Position,
                    stations.MechanicalStations[i - 1].Position), Lambda))
                throw new NumericalRangeException("The mechanical station distance is outside its range.");
        // Every present spring must stay a normal number after its exact power-of-two normalization.
        foreach (MechanicalStation station in stations.MechanicalStations)
        {
            if (station.ElasticWz)
                BendingPreparation.ScaleTranslationalStiffness(station.Springs.Translational, l, k);
            if (station.ElasticPsiZ)
                BendingPreparation.ScaleRotationalStiffness(station.Springs.Rotational, l, k);
        }
        return scaling;
    }

    /// <summary>The normalized principal stiffness K / K*, rounded once.</summary>
    internal static double Normalized(double e, double i, int stiffnessExponent) =>
        ExactRange.RoundInRange(ExactUnits(e) * ExactUnits(i), BigInteger.One, ProductExponent - stiffnessExponent,
            "normalized principal stiffness");
}

/// <summary>
/// The normalization of the coupled solver: the length exponent l, the stiffness exponent k = floor(log2 Kmax), the
/// excitation exponent and the legacy state and load exponents with k in place of the exponent of EI. The state exponents
/// are in the order [w, psi, m, v] and apply to both directions.
/// </summary>
internal sealed record InstalledScaling(int EL, int EK, int EF, System.Collections.Immutable.ImmutableArray<int> StateExponents,
    int ForceExponent, int MomentExponent, int LineLoadExponent, bool IsUnloaded, ExcitationBounds Excitation);
