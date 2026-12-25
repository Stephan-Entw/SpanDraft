using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

/// <summary>A point or direction for calculations that choose a place. What was chosen is examined with error bounds afterwards.</summary>
internal readonly record struct SpaceVector(double X, double Y, double Z)
{
    internal static SpaceVector Of(PlacedPoint point) => new(point.X, point.Y, point.Z);
    internal static SpaceVector Of(BoundedVector vector) => new(vector.X.Value, vector.Y.Value, vector.Z.Value);

    internal double Length => Math.Sqrt(Dot(this));

    public static SpaceVector operator +(SpaceVector a, SpaceVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static SpaceVector operator -(SpaceVector a, SpaceVector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static SpaceVector operator *(SpaceVector a, double factor) => new(a.X * factor, a.Y * factor, a.Z * factor);

    internal double Dot(SpaceVector other) => X * other.X + Y * other.Y + Z * other.Z;
    internal SpaceVector Cross(SpaceVector other) => new(Y * other.Z - Z * other.Y, Z * other.X - X * other.Z, X * other.Y - Y * other.X);
    internal SpaceVector Normalized() => this * (1 / Length);

    /// <summary>
    /// The point in the place of another one. In a plane of constant height it is exact, because it is chosen and not measured.
    /// In any other plane it lies there within the rounding only.
    /// </summary>
    internal BoundedVector InPlaceOf(BoundedVector original, double rounding) => original.Z.Error == 0 && original.Z.Value == Z
        ? new(X, Y, Z) : new(new(X, original.X.Error + rounding), new(Y, original.Y.Error + rounding), new(Z, original.Z.Error + rounding));
}
