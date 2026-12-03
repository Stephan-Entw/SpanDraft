using SpanDraft.Import.Placement;

namespace SpanDraft.Import;

/// <summary>A position after placement, in the coordinates of its drawing space.</summary>
public readonly record struct PlacedPoint(double X, double Y, double Z);

/// <summary>A direction or offset after placement.</summary>
public readonly record struct PlacedVector(double X, double Y, double Z);

/// <summary>
/// A finite, non-singular affine placement from definition coordinates into a drawing space.
/// It keeps the full composed linear part, including shear, and is never decomposed.
/// </summary>
public sealed class AffinePlacement
{
    private readonly BoundedVector x;
    private readonly BoundedVector y;
    private readonly BoundedVector z;
    private readonly BoundedVector translation;

    private AffinePlacement(BoundedVector x, BoundedVector y, BoundedVector z, BoundedVector translation) =>
        (this.x, this.y, this.z, this.translation) = (x, y, z, translation);

    internal static AffinePlacement Identity { get; } =
        new(BoundedVector.UnitX, BoundedVector.UnitY, BoundedVector.UnitZ, new(0, 0, 0));

    public PlacedVector XAxis => x.Vector;
    public PlacedVector YAxis => y.Vector;
    public PlacedVector ZAxis => z.Vector;
    public PlacedPoint Translation => translation.Point;

    public PlacedPoint TransformPoint(RawPoint point) => Point(BoundedVector.Exact(point)).Point;

    public PlacedVector TransformVector(RawVector vector) => Direction(BoundedVector.Exact(vector)).Vector;

    // The identity returns its input unchanged, so drawing-space values stay bit-identical.
    internal BoundedVector Direction(BoundedVector vector) =>
        ReferenceEquals(this, Identity) ? vector : x * vector.X + y * vector.Y + z * vector.Z;

    internal BoundedVector Point(BoundedVector point) =>
        ReferenceEquals(this, Identity) ? point : translation + Direction(point);

    // Null unless every value is finite and the linear part is provably non-singular.
    internal static AffinePlacement? TryCreate(BoundedVector x, BoundedVector y, BoundedVector z, BoundedVector translation)
    {
        if (!x.IsFinite || !y.IsFinite || !z.IsFinite || !translation.IsFinite ||
            x.Magnitude == 0 || y.Magnitude == 0 || z.Magnitude == 0)
            return null;
        // Exact column scaling keeps the determinant away from overflow and underflow.
        var determinant = x.ScaleB(-Math.ILogB(x.Magnitude))
            .Dot(y.ScaleB(-Math.ILogB(y.Magnitude)).Cross(z.ScaleB(-Math.ILogB(z.Magnitude))));
        return determinant.IsFinite && !determinant.MayBeZero ? new(x, y, z, translation) : null;
    }

    // This placement applied after the local one.
    internal AffinePlacement? TryCompose(AffinePlacement local) =>
        TryCreate(Direction(local.x), Direction(local.y), Direction(local.z), Point(local.translation));

    // One INSERT array cell. The grid offset is rotated with the INSERT and is not scaled.
    internal static AffinePlacement? TryCreateInsertCell(ObjectBasis basis, BoundedVector insertion, Bounded sine,
        Bounded cosine, BoundedVector scale, BoundedVector basePoint, Bounded gridX, Bounded gridY)
    {
        var rotatedX = basis.X * cosine + basis.Y * sine;
        var rotatedY = basis.Y * cosine - basis.X * sine;
        var x = rotatedX * scale.X;
        var y = rotatedY * scale.Y;
        var z = basis.Z * scale.Z;
        var location = basis.ToOwner(insertion) + rotatedX * gridX + rotatedY * gridY;
        return TryCreate(x, y, z, location - (x * basePoint.X + y * basePoint.Y + z * basePoint.Z));
    }
}
