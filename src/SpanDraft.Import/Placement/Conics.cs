namespace SpanDraft.Import.Placement;

// A placed conic. PlaneWitnesses are well-conditioned points that span exactly the plane of the conic.
internal sealed record ConicShape(BoundedVector Center, BoundedVector U, BoundedVector V, double StartParameter,
    Bounded SweepBounds, bool IsClosed, BoundedVector? Start, BoundedVector? End, BoundedVector[] PlaneWitnesses)
{
    internal bool IsFinite => Center.IsFinite && U.IsFinite && V.IsFinite && SweepBounds.IsFinite &&
        Start is not { IsFinite: false } && End is not { IsFinite: false } && PlaneWitnesses.All(p => p.IsFinite);
}

internal static class Conics
{
    // A positive claim is withheld where its roundoff bound exceeds this fraction of the relevant scale.
    private const int ClaimBits = 26;

    internal static bool IsPrecise(Dyadic bound, Dyadic scale) => !(bound * Math.ScaleB(1, ClaimBits)).Exceeds(scale);

    // Whether the two vectors provably span a plane.
    internal static bool SpanPlane(BoundedVector u, BoundedVector v)
    {
        var (a, da) = Split(u);
        var (b, db) = Split(v);
        var cross = a.Cross(b);
        var bound = a.Abs().CrossBound(da, b.Abs(), db);
        return (cross.X.Abs().Exceeds(bound.X) || cross.Y.Abs().Exceeds(bound.Y) || cross.Z.Abs().Exceeds(bound.Z)) &&
            IsPrecise(bound.Magnitude, a.Magnitude * b.Magnitude);
    }

    // The radius where the placed basis is orthogonal and equally long within its own roundoff.
    internal static Bounded? CircleRadius(BoundedVector u, BoundedVector v)
    {
        var (a, da) = Split(u);
        var (b, db) = Split(v);
        var dot = a.Dot(b);
        var dotBound = a.Abs().DotBound(da, b.Abs(), db);
        var difference = a.Dot(a) - b.Dot(b);
        var differenceBound = a.Abs().DotBound(da, a.Abs(), da) + b.Abs().DotBound(db, b.Abs(), db);
        var scale = a.Dot(a);
        if (dot.Abs().Exceeds(dotBound) || difference.Abs().Exceeds(differenceBound) ||
            !IsPrecise(dotBound, scale) || !IsPrecise(differenceBound, scale))
            return null;
        return u.Length();
    }

    private static (DyadicVector Value, DyadicVector Error) Split(BoundedVector vector) =>
        (DyadicVector.Values(vector), DyadicVector.Errors(vector));
}
