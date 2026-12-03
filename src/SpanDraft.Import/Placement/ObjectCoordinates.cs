namespace SpanDraft.Import.Placement;

// The right-handed object coordinate system of an entity normal, expressed in the owner frame.
internal readonly record struct ObjectBasis(BoundedVector X, BoundedVector Y, BoundedVector Z)
{
    private const double WorldAxisThreshold = 1.0 / 64;

    // The DXF Arbitrary Axis Algorithm. A degenerate normal has no object coordinate system.
    internal static ObjectBasis? FromNormal(BoundedVector normal)
    {
        if (normal.Normalized() is not { } z)
            return null;
        bool nearWorldZ = Math.Abs(z.X.Value) < WorldAxisThreshold && Math.Abs(z.Y.Value) < WorldAxisThreshold;
        if ((nearWorldZ ? BoundedVector.UnitY : BoundedVector.UnitZ).Cross(z).Normalized() is not { } x ||
            z.Cross(x).Normalized() is not { } y)
            return null;
        return new(x, y, z);
    }

    // A direction or position given in object coordinates, expressed in the owner frame.
    internal BoundedVector ToOwner(BoundedVector local) => X * local.X + Y * local.Y + Z * local.Z;
}
