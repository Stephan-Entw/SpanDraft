using System.Numerics;

namespace SpanDraft.Tests.SolverReference;

// DEV-96 coupled bending contract (docs/COUPLED_BENDING.md). Test-only exact arithmetic on BigInteger fractions.
// Deliberately independent of Core and Solver: no product types, geometry, transforms or solver code.

/// <summary>Reduced exact fractions for the coupled bending reference.</summary>
internal static class ExactRational
{
    internal static readonly SolverExactNumber Zero = SolverExactNumber.Integer(0);
    internal static readonly SolverExactNumber One = SolverExactNumber.Integer(1);

    internal static SolverExactNumber R(long numerator, long denominator = 1)
    {
        if (denominator == 0)
            throw new ArgumentOutOfRangeException(nameof(denominator));
        return SolverExactLinearAlgebra.Reduce(denominator > 0
            ? new SolverExactNumber(numerator, denominator)
            : new SolverExactNumber(-(BigInteger)numerator, -(BigInteger)denominator));
    }

    internal static SolverExactNumber Reduced(SolverExactNumber value) => SolverExactLinearAlgebra.Reduce(value);
    internal static SolverExactNumber Negate(SolverExactNumber value) => Reduced(Zero - value);
    internal static bool IsZero(SolverExactNumber value) => value.Numerator.IsZero;
    internal static bool Same(SolverExactNumber a, SolverExactNumber b) => a.CompareTo(b) == 0;
    /// <summary>Approximate value for diagnostics only.</summary>
    internal static double ToDouble(SolverExactNumber value) => (double)value.Numerator / (double)value.Denominator;

    /// <summary>Exact check |actual − expected| ≤ tolerance, with the tolerance taken exactly from Binary64.</summary>
    internal static bool Within(SolverExactNumber actual, SolverExactNumber expected, double tolerance) =>
        (actual - expected).Abs().CompareTo(SolverExactNumber.From(tolerance)) <= 0;

    internal static string Format(SolverExactNumber value)
    {
        SolverExactNumber reduced = Reduced(value);
        return reduced.Denominator.IsOne ? $"{reduced.Numerator}" : $"{reduced.Numerator}/{reduced.Denominator}";
    }
}

/// <summary>A global y/z pair: w = [wy, wz], psi, p = [Py, Pz], q, m = [Mz, My] or c = [Cz, Cy].</summary>
internal readonly record struct CoupledVector(SolverExactNumber Y, SolverExactNumber Z)
{
    internal static CoupledVector Zero => new(ExactRational.Zero, ExactRational.Zero);
    internal static CoupledVector Of(SolverExactNumber y, SolverExactNumber z) =>
        new(ExactRational.Reduced(y), ExactRational.Reduced(z));

    public static CoupledVector operator +(CoupledVector a, CoupledVector b) => Of(a.Y + b.Y, a.Z + b.Z);
    public static CoupledVector operator -(CoupledVector a, CoupledVector b) => Of(a.Y - b.Y, a.Z - b.Z);
    public static CoupledVector operator *(SolverExactNumber s, CoupledVector v) => Of(s * v.Y, s * v.Z);

    internal SolverExactNumber Dot(CoupledVector other) => ExactRational.Reduced(Y * other.Y + Z * other.Z);
    internal CoupledVector MirrorY() => Of(ExactRational.Zero - Y, Z);
    internal bool SameAs(CoupledVector other) => ExactRational.Same(Y, other.Y) && ExactRational.Same(Z, other.Z);
    public override string ToString() => $"[{ExactRational.Format(Y)}, {ExactRational.Format(Z)}]";
}

/// <summary>
/// Symmetric 2×2 matrix [[A11, A12], [A12, A22]] in global (y, z) order. As section tensor
/// J = [[Iz, Iyz], [Iyz, Iy]] = ∫ [Y Z]ᵀ [Y Z] dA.
/// </summary>
internal readonly record struct Symmetric2(SolverExactNumber A11, SolverExactNumber A12, SolverExactNumber A22)
{
    internal static Symmetric2 SectionTensor(SolverExactNumber iz, SolverExactNumber iyz, SolverExactNumber iy) =>
        Of(iz, iyz, iy);

    internal static Symmetric2 Of(SolverExactNumber a11, SolverExactNumber a12, SolverExactNumber a22) =>
        new(ExactRational.Reduced(a11), ExactRational.Reduced(a12), ExactRational.Reduced(a22));

    internal SolverExactNumber Iz => A11;
    internal SolverExactNumber Iyz => A12;
    internal SolverExactNumber Iy => A22;
    internal SolverExactNumber Determinant => ExactRational.Reduced(A11 * A22 - A12 * A12);

    internal Symmetric2 Inverse()
    {
        SolverExactNumber det = Determinant;
        if (ExactRational.IsZero(det))
            throw new InvalidOperationException("The section tensor is singular.");
        return Of(A22 / det, ExactRational.Zero - A12 / det, A11 / det);
    }

    internal Symmetric2 Scale(SolverExactNumber factor) => Of(factor * A11, factor * A12, factor * A22);
    internal Symmetric2 MirrorY() => Of(A11, ExactRational.Zero - A12, A22);

    public static CoupledVector operator *(Symmetric2 a, CoupledVector v) =>
        CoupledVector.Of(a.A11 * v.Y + a.A12 * v.Z, a.A12 * v.Y + a.A22 * v.Z);

    internal bool SameAs(Symmetric2 other) => ExactRational.Same(A11, other.A11) &&
        ExactRational.Same(A12, other.A12) && ExactRational.Same(A22, other.A22);

    public override string ToString() =>
        $"[[{ExactRational.Format(A11)}, {ExactRational.Format(A12)}], [{ExactRational.Format(A12)}, {ExactRational.Format(A22)}]]";
}

/// <summary>
/// Installation rotation about +x, from +y toward +z: R(a) = [[cos a, −sin a], [sin a, cos a]].
/// 0°, ±90°, ±180° and Pythagorean pairs are mathematically exact. Any other angle carries the Binary64 cos/sin
/// values exactly, so its results are exact only relative to those rounded inputs.
/// </summary>
internal readonly record struct InstallationRotation(SolverExactNumber Cos, SolverExactNumber Sin)
{
    internal static InstallationRotation Identity => new(ExactRational.One, ExactRational.Zero);

    /// <summary>Normalizes to (−180°, 180°] and takes exact branches at 0°, 90°, −90° and 180°.</summary>
    internal static InstallationRotation Degrees(double degrees)
    {
        double normalized = NormalizeDegrees(degrees);
        return normalized switch
        {
            0 => Identity,
            90 => new(ExactRational.Zero, ExactRational.One),
            -90 => new(ExactRational.Zero, ExactRational.R(-1)),
            180 => new(ExactRational.R(-1), ExactRational.Zero),
            _ => new(SolverExactNumber.From(Math.Cos(normalized * Math.PI / 180)),
                SolverExactNumber.From(Math.Sin(normalized * Math.PI / 180)))
        };
    }

    internal static double NormalizeDegrees(double degrees)
    {
        if (!double.IsFinite(degrees))
            throw new ArgumentOutOfRangeException(nameof(degrees));
        double normalized = Math.IEEERemainder(degrees, 360);
        return normalized <= -180 ? normalized + 360 : normalized == 0 ? 0 : normalized;
    }

    internal static InstallationRotation Pythagorean(SolverExactNumber cos, SolverExactNumber sin)
    {
        if (!ExactRational.Same(cos * cos + sin * sin, ExactRational.One))
            throw new ArgumentException("A Pythagorean rotation needs cos² + sin² = 1 exactly.");
        return new(ExactRational.Reduced(cos), ExactRational.Reduced(sin));
    }

    internal InstallationRotation Then(InstallationRotation next) => new(
        ExactRational.Reduced(next.Cos * Cos - next.Sin * Sin), ExactRational.Reduced(next.Sin * Cos + next.Cos * Sin));

    internal CoupledVector Apply(CoupledVector v) => CoupledVector.Of(Cos * v.Y - Sin * v.Z, Sin * v.Y + Cos * v.Z);

    /// <summary>J(a) = R(a) J0 R(a)ᵀ.</summary>
    internal Symmetric2 Apply(Symmetric2 j)
    {
        SolverExactNumber cc = Cos * Cos, ss = Sin * Sin, cs = Cos * Sin;
        return Symmetric2.Of(
            cc * j.A11 - (cs + cs) * j.A12 + ss * j.A22,
            cs * j.A11 + (cc - ss) * j.A12 - cs * j.A22,
            ss * j.A11 + (cs + cs) * j.A12 + cc * j.A22);
    }
}

/// <summary>Legacy selected axis of a planar segment.</summary>
internal enum LegacyAxis { Y, Z, U, V }

internal static class CoupledBendingContract
{
    /// <summary>
    /// Rotation that maps the old axis's positive transverse side to global +z: Y → 0°, Z → +90°, U → −φ,
    /// V → 90° − φ, where φ is the angle of principal axis e₁ from +y toward +z. Normalized to (−180°, 180°].
    /// </summary>
    internal static double LegacyInstallationDegrees(LegacyAxis axis, double principalAngleDegrees) =>
        InstallationRotation.NormalizeDegrees(axis switch
        {
            LegacyAxis.Y => 0,
            LegacyAxis.Z => 90,
            LegacyAxis.U => -principalAngleDegrees,
            LegacyAxis.V => 90 - principalAngleDegrees,
            _ => throw new ArgumentOutOfRangeException(nameof(axis))
        });

    /// <summary>sigma_x(y, z) = −[y z] J⁻¹ m for centroid-relative section coordinates (y, z).</summary>
    internal static SolverExactNumber BendingStress(CoupledVector centroidRelativePoint, Symmetric2 j, CoupledVector m) =>
        ExactRational.Negate(centroidRelativePoint.Dot(j.Inverse() * m));
}
