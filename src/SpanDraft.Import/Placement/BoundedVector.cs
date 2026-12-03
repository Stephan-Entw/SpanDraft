namespace SpanDraft.Import.Placement;

// A point or vector with componentwise placement error bounds.
internal readonly record struct BoundedVector(Bounded X, Bounded Y, Bounded Z)
{
    internal static BoundedVector UnitX => new(1, 0, 0);
    internal static BoundedVector UnitY => new(0, 1, 0);
    internal static BoundedVector UnitZ => new(0, 0, 1);

    internal static BoundedVector Exact(RawPoint point) => new(point.X, point.Y, point.Z);
    internal static BoundedVector Exact(RawVector vector) => new(vector.X, vector.Y, vector.Z);

    internal bool IsFinite => X.IsFinite && Y.IsFinite && Z.IsFinite;

    // Whether the true vector cannot be told from zero.
    internal bool MayBeZero => X.MayBeZero && Y.MayBeZero && Z.MayBeZero;

    internal PlacedPoint Point => new(X.Value, Y.Value, Z.Value);
    internal PlacedVector Vector => new(X.Value, Y.Value, Z.Value);
    internal double Magnitude => Math.Max(Math.Abs(X.Value), Math.Max(Math.Abs(Y.Value), Math.Abs(Z.Value)));

    public static BoundedVector operator -(BoundedVector a) => new(-a.X, -a.Y, -a.Z);
    public static BoundedVector operator +(BoundedVector a, BoundedVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static BoundedVector operator -(BoundedVector a, BoundedVector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static BoundedVector operator *(BoundedVector a, Bounded factor) => new(a.X * factor, a.Y * factor, a.Z * factor);

    internal Bounded Dot(BoundedVector other) => X * other.X + Y * other.Y + Z * other.Z;

    internal BoundedVector Cross(BoundedVector other) =>
        new(Y * other.Z - Z * other.Y, Z * other.X - X * other.Z, X * other.Y - Y * other.X);

    internal BoundedVector ScaleB(int exponent) => new(X.ScaleB(exponent), Y.ScaleB(exponent), Z.ScaleB(exponent));

    internal Bounded Length()
    {
        if (Magnitude == 0)
            return Bounded.Sqrt(Dot(this));
        int exponent = Math.ILogB(Magnitude);
        var scaled = ScaleB(-exponent);
        return Bounded.Sqrt(scaled.Dot(scaled)).ScaleB(exponent);
    }

    // Null for a zero or non-finite vector. No substitute direction is chosen.
    internal BoundedVector? Normalized()
    {
        if (!IsFinite || MayBeZero)
            return null;
        // An exact power-of-two scale avoids overflow and underflow of the squared length.
        var scaled = ScaleB(-Math.ILogB(Magnitude));
        var length = Bounded.Sqrt(scaled.Dot(scaled));
        var result = new BoundedVector(scaled.X / length, scaled.Y / length, scaled.Z / length);
        return result.IsFinite ? result : null;
    }
}
