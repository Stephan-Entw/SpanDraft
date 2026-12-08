using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

internal sealed record BendingPreparation(int EL, int EEI, int EF, ImmutableArray<int> StateExponents,
    int ForceExponent, int MomentExponent, int LineLoadExponent, bool IsUnloaded, ExcitationBounds Excitation,
    ImmutableArray<RoundCounted> IntervalEI)
{
    /// <summary>The net loads of a global bending beam; null on the planar reference path.</summary>
    internal NetLoads? Net { get; init; }

    /// <summary>
    /// With net loads (the global bending path) the original inputs and geometry are checked as before, while the
    /// excitation and the load range rules apply to the net data that the solve consumes.
    /// </summary>
    internal static BendingPreparation Create(MechanicalInput input, StationModel stations, NetLoads? net = null)
    {
        CheckInput(input.Length);
        foreach (StiffnessSection section in input.Sections)
        {
            CheckInput(section.Start);
            CheckInput(section.End);
            CheckInput(section.EI);
        }
        if (!IsPositive(input.Length) || !IsNormal(input.Length) ||
            input.Sections.Any(section => !IsPositive(section.EI) || !IsNormal(section.EI)))
            throw new NumericalRangeException("Length and EI must be positive normal reference scales.");
        foreach (RigidRestraint restraint in input.Restraints)
            CheckInput(restraint.Position);
        foreach (ElasticRestraint elastic in input.ElasticRestraints)
        {
            CheckInput(elastic.Position);
            CheckInput(elastic.TranslationalStiffness);
            CheckInput(elastic.RotationalStiffness);
        }
        foreach (InternalMomentRelease release in input.MomentReleases)
            CheckInput(release.Position);
        foreach (TransversePointForce force in input.PointForces)
        {
            CheckInput(force.Position);
            CheckInput(force.Newtons);
        }
        foreach (AppliedPointMoment moment in input.PointMoments)
        {
            CheckInput(moment.Position);
            CheckInput(moment.NewtonMeters);
        }
        foreach (TransverseLineLoad load in input.LineLoads)
        {
            CheckInput(load.Start);
            CheckInput(load.End);
            CheckInput(load.StartNewtonsPerMeter);
            CheckInput(load.EndNewtonsPerMeter);
        }

        int eL = PowerOfTwoExponent(input.Length);
        // The normalization follows the stiffest section; every other section must stay a normal number.
        int eEI = PowerOfTwoExponent(input.Sections.Max(section => section.EI));
        RoundCounted[] sectionEI = input.Sections.Select(section =>
        {
            var e = new RoundCounted(ScaleByPowerOfTwo(section.EI, -eEI), 1);
            e.RequireNormal();
            return e;
        }).ToArray();
        ImmutableArray<RoundCounted> intervalEI = stations.IntervalSections.Select(index => sectionEI[index])
            .ToImmutableArray();
        if (input.Length < ScaleByPowerOfTwo(1, -968))
            throw new NumericalRangeException("Beam length is below the contract range.");

        bool unloaded = net?.IsZero ?? BendingExcitation.IsUnloaded(input);
        ExcitationBounds excitation = unloaded ? default
            : net?.Excitation(input.Length) ?? BendingExcitation.Excitation(input);
        BendingPreparation preparation;
        try
        {
            checked
            {
                int eF = unloaded ? 0 : excitation.Exponent + 2 * eL - eEI;
                preparation = new(eL, eEI, eF, [eL + eF, eF, eEI - eL + eF, eEI - 2 * eL + eF],
                    2 * eL - eEI - eF, eL - eEI - eF, 3 * eL - eEI - eF, unloaded, excitation, intervalEI);
            }
        }
        catch (OverflowException)
        {
            throw new NumericalRangeException("The normalization exponents exceed the integer range.");
        }

        // The net loads are range checked where they are formed (PreparedBendingLoads).
        if (net is null)
        {
            foreach (TransversePointForce force in input.PointForces)
                CheckScaled(force.Newtons, preparation.ForceExponent);
            foreach (AppliedPointMoment moment in input.PointMoments)
                CheckScaled(moment.NewtonMeters, preparation.MomentExponent);
            foreach (TransverseLineLoad load in input.LineLoads)
            {
                CheckScaled(load.StartNewtonsPerMeter, preparation.LineLoadExponent);
                CheckScaled(load.EndNewtonsPerMeter, preparation.LineLoadExponent);
            }
        }
        foreach (TransverseLineLoad load in input.LineLoads)
        {
            // Gradual subtraction: a subnormal width must not be flushed to zero by FTZ (DEV-96 plan, R3).
            double distance = ScaleByPowerOfTwo(GradualArithmetic.Subtract(load.End, load.Start), -eL);
            if (distance < ScaleByPowerOfTwo(1, -969))
                throw new NumericalRangeException("The normalized distributed load length is too small.");
        }
        for (int i = 1; i < stations.MechanicalStations.Length; i++)
            if (ExactOrder.LessOrEqual(GradualArithmetic.Subtract(stations.MechanicalStations[i].Position,
                    stations.MechanicalStations[i - 1].Position), Lambda))
                throw new NumericalRangeException("The mechanical station distance is outside its range.");
        return preparation with { Net = net };
    }

    /// <summary>
    /// The transverse spring stiffness k in the units of the normalized state, k·2^(3·e_L − e_EI): an exact power-of-two
    /// scaling that must stay normal. It has no rounding, so it enters the matrix without a data error.
    /// </summary>
    internal static RoundCounted ScaleTranslationalStiffness(double stiffness, int lengthExponent, int stiffnessExponent) =>
        ScaleStiffness(stiffness, 3, lengthExponent, stiffnessExponent);

    /// <summary>The rotational spring stiffness k_θ in the units of the normalized state, k_θ·2^(e_L − e_EI).</summary>
    internal static RoundCounted ScaleRotationalStiffness(double stiffness, int lengthExponent, int stiffnessExponent) =>
        ScaleStiffness(stiffness, 1, lengthExponent, stiffnessExponent);

    private static RoundCounted ScaleStiffness(double stiffness, int lengthPower, int lengthExponent,
        int stiffnessExponent)
    {
        int shift;
        try
        {
            shift = checked(lengthPower * lengthExponent - stiffnessExponent);
        }
        catch (OverflowException)
        {
            throw new NumericalRangeException("The spring stiffness exponent exceeds the integer range.");
        }
        var scaled = new RoundCounted(ScaleByPowerOfTwo(stiffness, shift));
        scaled.RequireNormal();
        return scaled;
    }

    internal static void CheckInput(double value)
    {
        if (!IsZero(value) && !IsNormal(value))
            throw new NumericalRangeException("Every required nonzero input must be finite and normal.");
    }

    internal static void CheckScaled(double value, int exponent)
    {
        if (IsZero(value))
            return;
        double scaled = ScaleByPowerOfTwo(value, exponent);
        if (!IsFinite(scaled) || !(Abs(scaled) > Lambda))
            throw new NumericalRangeException("A normalized load primitive is outside its range.");
    }
}

internal readonly record struct TransferCoefficients(RoundCounted A, RoundCounted AE,
    RoundCounted A2, RoundCounted A3)
{
    /// <summary>The transfer coefficients of one mechanical interval with the stiffness of its own section.</summary>
    internal static TransferCoefficients Create(double start, double end, BendingPreparation preparation,
        int interval = 0)
    {
        RoundCounted a = RoundCounted.Distance(end, start, preparation.EL);
        RoundCounted e = preparation.IntervalEI[interval];
        RoundCounted square = a * a;
        var coefficients = new TransferCoefficients(a, a / e, (square / 2) / e, ((square * a) / 6) / e);
        coefficients.A.RequireNormal();
        coefficients.AE.RequireNormal();
        coefficients.A2.RequireNormal();
        coefficients.A3.RequireNormal();
        return coefficients;
    }
}
