namespace SpanDraft.Import.Placement;

// The right-handed object coordinate system of an entity normal, expressed in the owner frame.
internal readonly record struct ObjectBasis(BoundedVector X, BoundedVector Y, BoundedVector Z)
{
    private const double AxisFactor = 4095;

    // The DXF Arbitrary Axis Algorithm requires a usable normal and a provable axis choice.
    internal static ObjectBasis? FromNormal(BoundedVector normal)
    {
        if (!normal.IsFinite || normal.MayBeZero)
            return null;
        var nearWorldZ = IsNearWorldZ(DyadicVector.Values(normal), DyadicVector.Errors(normal));
        return nearWorldZ is { } near ? Build(normal, near) : null;
    }

    internal static ObjectBasis? FromNormal(DyadicVector normal, DyadicVector error)
    {
        if (IsNearWorldZ(normal, error) is not { } nearWorldZ)
            return null;
        // The exact normal can exceed the binary64 range. Choose the axis before scaling and rounding it.
        int scale = -normal.Magnitude.Order;
        return Build(new(normal.X.ToBounded(scale, error.X), normal.Y.ToBounded(scale, error.Y),
            normal.Z.ToBounded(scale, error.Z)), nearWorldZ);
    }

    private static bool? IsNearWorldZ(DyadicVector normal, DyadicVector error)
    {
        var (xLower, xUpper) = SquaredBounds(normal.X, error.X);
        var (yLower, yUpper) = SquaredBounds(normal.Y, error.Y);
        var (zLower, zUpper) = SquaredBounds(normal.Z, error.Z);
        if (IsBelowAxisThreshold(xUpper, yLower + zLower) && IsBelowAxisThreshold(yUpper, xLower + zLower))
            return true;

        // Minimize 4095 * max(x², y²) - min(x², y²) over both component intervals.
        var (largerLower, otherUpper) = yLower.Exceeds(xLower) ? (yLower, xUpper) : (xLower, yUpper);
        var smallerAtMinimum = otherUpper.Exceeds(largerLower) ? largerLower : otherUpper;
        var limit = AxisFactor * largerLower - smallerAtMinimum;
        return zUpper.Exceeds(limit) ? null : false;
    }

    // |component| / |normal| < 1/64, squared and rearranged.
    internal static bool IsBelowAxisThreshold(Dyadic componentSquared, Dyadic otherSquared) =>
        otherSquared.Exceeds(AxisFactor * componentSquared);

    private static (Dyadic Lower, Dyadic Upper) SquaredBounds(Dyadic value, Dyadic error)
    {
        var magnitude = value.Abs();
        var lower = magnitude - error;
        var upper = magnitude + error;
        return (lower.Sign > 0 ? lower * lower : default, upper * upper);
    }

    private static ObjectBasis? Build(BoundedVector normal, bool nearWorldZ)
    {
        if (normal.Normalized() is not { } z)
            return null;
        if ((nearWorldZ ? BoundedVector.UnitY : BoundedVector.UnitZ).Cross(z).Normalized() is not { } x ||
            z.Cross(x).Normalized() is not { } y)
            return null;
        return new(x, y, z);
    }

    // A direction or position given in object coordinates, expressed in the owner frame.
    internal BoundedVector ToOwner(BoundedVector local) => X * local.X + Y * local.Y + Z * local.Z;
}
