using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

/// <summary>A stored section coordinate pair, unchanged from the geometry.</summary>
internal readonly record struct StressPoint(double Y, double Z);

/// <summary>One element of the outer contour with its stored endpoints.</summary>
internal abstract record StressElement(StressPoint Start, StressPoint End);

internal sealed record StressLine(StressPoint Start, StressPoint End) : StressElement(Start, End);

/// <summary>An arc by centre, endpoints and direction; the exact distance of RadiusAnchor from Center is its radius.</summary>
internal sealed record StressArc(StressPoint Start, StressPoint End, StressPoint Center, StressPoint RadiusAnchor,
    bool Counterclockwise) : StressElement(Start, End);

/// <summary>The retained computed centroid Origin + (High + Low) * 2^Exponent.</summary>
internal sealed record StressCentroid(StressPoint Origin, int Exponent, double YHigh, double YLow, double ZHigh,
    double ZLow);

/// <summary>The represented geometry of one segment: outer contour, centroid and canonical installation angle.</summary>
internal sealed record StressSectionGeometry(ImmutableArray<StressElement> Outer, StressCentroid Centroid,
    int InstallationQuarterTurns, double InstallationOffsetRadians);

/// <summary>An exact pair of section coordinates or gradient components.</summary>
internal readonly record struct ExactPoint(CandidateFraction Y, CandidateFraction Z)
{
    public static ExactPoint operator -(ExactPoint left, ExactPoint right) => new(left.Y - right.Y, left.Z - right.Z);
    public static ExactPoint operator -(ExactPoint value) => new(-value.Y, -value.Z);
    internal bool IsZero => Y.IsZero && Z.IsZero;
    internal CandidateFraction Dot(ExactPoint other) => Y * other.Y + Z * other.Z;
    internal CandidateFraction Cross(ExactPoint other) => Y * other.Z - Z * other.Y;
}

/// <summary>
/// An exact fibre of the outer boundary, relative to the centroid. A fixed fibre is <see cref="Point"/>. A radial fibre
/// is Point + sqrt(RadiusSquared) Direction / |Direction| with the arc centre as Point; no rounded arc point is formed.
/// </summary>
internal sealed record StressFiber(int Element, ExactPoint Point, CandidateFraction RadiusSquared, ExactPoint Direction)
{
    public ExactPoint Direction { get; } = Direction;

    private CandidateFraction DirectionSquared { get; } = Direction.Dot(Direction);

    internal bool IsRadial => !Direction.IsZero;

    internal static StressFiber Fixed(int element, ExactPoint point) =>
        new(element, point, CandidateFraction.Zero, new(CandidateFraction.Zero, CandidateFraction.Zero));

    /// <summary>The enclosure of Point . gradient for this fibre; exact for a fixed fibre.</summary>
    internal ExactInterval At(ExactPoint gradient)
    {
        CandidateFraction a = Point.Dot(gradient);
        if (!IsRadial)
            return ExactInterval.Point(a);
        if (Direction == gradient)
            return AlgebraicBracket.Of(a, RadiusSquared * DirectionSquared, 1);
        CandidateFraction v = Direction.Dot(gradient);
        return AlgebraicBracket.Of(a, RadiusSquared * v * v / DirectionSquared, v.Sign < 0 ? -1 : 1);
    }
}

/// <summary>The side of a manual section that carries a stress: the positive or negative transverse side.</summary>
internal enum ManualStressSide { Positive, Negative }

/// <summary>The fibre of a stress witness: a point of a geometric contour or a side of a manual section.</summary>
internal abstract record StressWitness
{
    private StressWitness()
    {
    }

    internal sealed record Contour(StressFiber Fiber) : StressWitness;

    internal sealed record Manual(ManualStressSide Side) : StressWitness;

    public static implicit operator StressWitness(StressFiber fibre) => new Contour(fibre);

    /// <summary>The contour fibre; only a geometric witness has one.</summary>
    internal StressFiber ContourFiber => this is Contour contour ? contour.Fiber
        : throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "A manual side has no contour fibre.");
}

/// <summary>
/// The two support operations of the stress search over one section: an upper bound for every gradient of a box, and a
/// fixed fibre with its proven lower bound for every gradient of the box.
/// </summary>
internal interface IStressSupport
{
    CandidateFraction Upper(ExactVector box);

    (CandidateFraction Lower, StressWitness Witness) LowerWitness(ExactVector box);
}

/// <summary>
/// The support of a manual section. The two components of a box are not gradient coordinates but the two stresses
/// sigma+ = -My / W+ and sigma- = My / W-; the support max(sigma+, sigma-) is convex.
/// </summary>
internal sealed class ManualSupport : IStressSupport
{
    internal static readonly ManualSupport Instance = new();

    public CandidateFraction Upper(ExactVector box) =>
        CandidateFraction.Compare(box.Y.High, box.Z.High) >= 0 ? box.Y.High : box.Z.High;

    /// <summary>The side with the greater lower endpoint, the positive one on an exact tie.</summary>
    public (CandidateFraction Lower, StressWitness Witness) LowerWitness(ExactVector box) =>
        CandidateFraction.Compare(box.Y.Low, box.Z.Low) >= 0
            ? (box.Y.Low, new StressWitness.Manual(ManualStressSide.Positive))
            : (box.Z.Low, new StressWitness.Manual(ManualStressSide.Negative));
}

/// <summary>
/// The support function of the represented outer contour (docs/NUMERICS.md#represented-geometry-and-support): every point of
/// a line element is a convex combination of its stored endpoints; an arc is the closed directed circular sector between
/// the rays to its stored endpoints with the exact radius of its anchor. Holes cannot change an extremum of a linear
/// function and are not represented.
/// </summary>
internal sealed class ContourSupport : IStressSupport
{
    private sealed record Sector(int Element, ExactPoint Center, CandidateFraction RadiusSquared, ExactPoint From,
        ExactPoint To, bool Full)
    {
        internal StressFiber Aligned(ExactPoint gradient) => new(Element, Center, RadiusSquared, gradient);

        // From and To are ordered counterclockwise.
        internal bool Contains(ExactPoint d)
        {
            if (d.IsZero) return false;
            if (Full) return true;
            bool afterFrom = From.Cross(d).Sign >= 0, beforeTo = d.Cross(To).Sign >= 0;
            return From.Cross(To).Sign < 0 ? afterFrom || beforeTo : afterFrom && beforeTo;
        }
    }

    // Per element in contour order: its fixed fibres, then its sector for the aligned radial fibre.
    private readonly ImmutableArray<(ImmutableArray<StressFiber> Fixed, Sector? Arc)> elements;

    /// <summary>The reserve of the preselection relative to extent times gradient size.</summary>
    internal const double PreselectionReserve = 1.0 / (1L << 40);

    // The binary64 sites of the same candidates in the same order: a fixed fibre as its rounded point, a sector as its
    // rounded centre and radius. Empty if the section leaves the range in which the error bound holds.
    private readonly record struct Site(StressFiber? Fixed, Sector? Arc, double Y, double Z, double Radius);

    private readonly ImmutableArray<Site> sites;
    private readonly double extent;

    internal ContourSupport(StressSectionGeometry geometry)
    {
        KernelFailureException.Require(!geometry.Outer.IsDefaultOrEmpty);
        ExactPoint centroid = Centroid(geometry.Centroid);
        var points = new HashSet<ExactPoint>();
        var builder = ImmutableArray.CreateBuilder<(ImmutableArray<StressFiber>, Sector?)>(geometry.Outer.Length);
        for (int i = 0; i < geometry.Outer.Length; i++)
        {
            StressElement element = geometry.Outer[i];
            var fibres = ImmutableArray.CreateBuilder<StressFiber>();
            foreach (StressPoint stored in new[] { element.Start, element.End })
            {
                ExactPoint point = Exact(stored) - centroid;
                if (points.Add(point))
                    fibres.Add(StressFiber.Fixed(i, point));
            }
            Sector? sector = null;
            if (element is StressArc arc)
            {
                ExactPoint center = Exact(arc.Center);
                ExactPoint radius = Exact(arc.RadiusAnchor) - center;
                CandidateFraction squared = radius.Dot(radius);
                ExactPoint start = Exact(arc.Start) - center, end = Exact(arc.End) - center;
                KernelFailureException.Require(squared.Sign > 0 && !start.IsZero && !end.IsZero);
                bool full = ExactOrder.Equal(arc.Start.Y, arc.End.Y) && ExactOrder.Equal(arc.Start.Z, arc.End.Z);
                if (!full && start.Cross(end).IsZero && start.Dot(end).Sign > 0)
                    throw new KernelFailureException(KernelFailureCause.NumericalRange,
                        "An arc with distinct endpoints on one ray has no unambiguous turn.");
                ExactPoint relative = center - centroid;
                fibres.Add(new(i, relative, squared, start));
                fibres.Add(new(i, relative, squared, end));
                sector = new(i, relative, squared, arc.Counterclockwise ? start : end,
                    arc.Counterclockwise ? end : start, full);
            }
            builder.Add((fibres.ToImmutable(), sector));
        }
        elements = builder.MoveToImmutable();
        (sites, extent) = Sites(elements);
    }

    private static (ImmutableArray<Site> Sites, double Extent) Sites(
        ImmutableArray<(ImmutableArray<StressFiber> Fixed, Sector? Arc)> elements)
    {
        var sites = ImmutableArray.CreateBuilder<Site>();
        double extent = 0;
        bool regular = true;
        foreach (var (fibres, sector) in elements)
        {
            foreach (StressFiber fibre in fibres)
            {
                double y = fibre.Point.Y.Round(), z = fibre.Point.Z.Round(), size = Math.Abs(y) + Math.Abs(z);
                if (fibre.IsRadial)
                {
                    double radiusSquared = fibre.RadiusSquared.Round();
                    double directionSquared = fibre.Direction.Dot(fibre.Direction).Round();
                    regular &= InRange(radiusSquared, 500) && InRange(directionSquared, 500);
                    double factor = Math.Sqrt(radiusSquared / directionSquared);
                    size += 2 * Math.Sqrt(radiusSquared);
                    y += factor * fibre.Direction.Y.Round();
                    z += factor * fibre.Direction.Z.Round();
                }
                extent = Math.Max(extent, size);
                sites.Add(new(fibre, null, y, z, 0));
            }
            // The limits of the sector are fixed fibres of the same element, so the extent already covers it.
            if (sector is not null)
                sites.Add(new(null, sector, sector.Center.Y.Round(), sector.Center.Z.Round(),
                    Math.Sqrt(sector.RadiusSquared.Round())));
        }
        return regular && InRange(extent, 250) ? (sites.ToImmutable(), extent) : ([], 0);
    }

    /// <summary>Whether a value lies in [2^-exponent, 2^exponent]; false for NaN.</summary>
    private static bool InRange(double value, int exponent) =>
        value >= Math.ScaleB(1, -exponent) && value <= Math.ScaleB(1, exponent);

    internal static ExactPoint Exact(StressPoint point) =>
        new(CandidateFraction.From(point.Y), CandidateFraction.From(point.Z));

    internal static ExactPoint Centroid(StressCentroid centroid)
    {
        CandidateFraction scale = CandidateFraction.Units(1, centroid.Exponent);
        CandidateFraction Coordinate(double origin, double high, double low) => CandidateFraction.From(origin) +
            (CandidateFraction.From(high) + CandidateFraction.From(low)) * scale;
        return new(Coordinate(centroid.Origin.Y, centroid.YHigh, centroid.YLow),
            Coordinate(centroid.Origin.Z, centroid.ZHigh, centroid.ZLow));
    }

    /// <summary>
    /// The candidate fibres for a gradient in a fixed order. They contain a maximizer of the support at that gradient.
    /// </summary>
    internal IEnumerable<StressFiber> Candidates(ExactPoint gradient)
    {
        foreach (var (fibres, sector) in elements)
        {
            foreach (StressFiber fibre in fibres)
                yield return fibre;
            if (sector is not null && sector.Contains(gradient))
                yield return sector.Aligned(gradient);
        }
    }

    /// <summary>
    /// The <see cref="Candidates"/> for a gradient without those whose smallest value over the corners is proven to be
    /// below that of another candidate (docs/NUMERICS.md#preselection-of-candidates). Binary64 only decides what is
    /// left out, never a value; the order is kept, so maxima, witnesses and ties are those of all candidates.
    /// </summary>
    internal IEnumerable<StressFiber> Relevant(ExactPoint gradient, IReadOnlyList<ExactPoint> corners)
    {
        var rounded = new (double Y, double Z, double Length)[corners.Count];
        double size = 0;
        bool regular = !sites.IsEmpty;
        for (int i = 0; i < rounded.Length; i++)
        {
            double y = corners[i].Y.Round(), z = corners[i].Z.Round(), sum = Math.Abs(y) + Math.Abs(z);
            regular &= InRange(sum, 250);
            rounded[i] = (y, z, Math.Sqrt(y * y + z * z));
            size = Math.Max(size, sum);
        }
        return regular ? Preselected(gradient, rounded, extent * size * PreselectionReserve) : Candidates(gradient);
    }

    private IEnumerable<StressFiber> Preselected(ExactPoint gradient, (double Y, double Z, double Length)[] corners,
        double reserve)
    {
        var values = new double[sites.Length];
        double reached = double.NegativeInfinity;
        for (int i = 0; i < values.Length; i++)
        {
            Site site = sites[i];
            double smallest = double.PositiveInfinity;
            // For a sector this is the value of its full circle, which no point of the arc exceeds.
            foreach (var (y, z, length) in corners)
                smallest = Math.Min(smallest, site.Y * y + site.Z * z + site.Radius * length);
            values[i] = smallest;
            if (site.Fixed is not null)
                reached = Math.Max(reached, smallest);
        }
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] < reached - reserve)
                continue;
            if (sites[i].Fixed is { } fibre)
                yield return fibre;
            else if (sites[i].Arc is { } sector && sector.Contains(gradient))
                yield return sector.Aligned(gradient);
        }
    }

    /// <summary>An upper bound of max p . gradient over the contour at an exact gradient.</summary>
    internal CandidateFraction Upper(ExactPoint gradient)
    {
        CandidateFraction? best = null;
        foreach (StressFiber fibre in Relevant(gradient, [gradient]))
        {
            CandidateFraction high = fibre.At(gradient).High;
            if (best is not { } current || CandidateFraction.Compare(high, current) > 0)
                best = high;
        }
        return best!.Value;
    }

    /// <summary>An upper bound of the support of every gradient in the box: the support is convex, so its corners do.</summary>
    internal CandidateFraction Upper(ExactVector box)
    {
        CandidateFraction? best = null;
        foreach (ExactPoint corner in Corners(box))
        {
            CandidateFraction next = Upper(corner);
            if (best is not { } current || CandidateFraction.Compare(next, current) > 0)
                best = next;
        }
        return best!.Value;
    }

    /// <summary>
    /// A fibre with a lower bound of its stress for every gradient of the box (the same fibre at all four corners). The
    /// candidates aligned with the midpoint gradient are a heuristic choice; the bound itself is proven.
    /// </summary>
    internal (CandidateFraction Lower, StressFiber Fiber) Witness(ExactVector box)
    {
        ExactPoint[] corners = Corners(box);
        CandidateFraction? best = null;
        StressFiber? chosen = null;
        foreach (StressFiber fibre in Relevant(new(box.Y.Midpoint, box.Z.Midpoint), corners))
        {
            CandidateFraction? lower = null;
            foreach (ExactPoint corner in corners)
            {
                CandidateFraction next = fibre.At(corner).Low;
                if (lower is not { } smallest || CandidateFraction.Compare(next, smallest) < 0)
                    lower = next;
            }
            if (best is not { } current || CandidateFraction.Compare(lower!.Value, current) > 0)
                (best, chosen) = (lower, fibre);
        }
        return (best!.Value, chosen!);
    }

    (CandidateFraction Lower, StressWitness Witness) IStressSupport.LowerWitness(ExactVector box)
    {
        var (lower, fibre) = Witness(box);
        return (lower, fibre);
    }

    CandidateFraction IStressSupport.Upper(ExactVector box) => Upper(box);

    private static ExactPoint[] Corners(ExactVector box)
    {
        CandidateFraction[] y = box.Y.Low == box.Y.High ? [box.Y.Low] : [box.Y.Low, box.Y.High];
        CandidateFraction[] z = box.Z.Low == box.Z.High ? [box.Z.Low] : [box.Z.Low, box.Z.High];
        var corners = new ExactPoint[y.Length * z.Length];
        for (int i = 0; i < y.Length; i++)
            for (int j = 0; j < z.Length; j++)
                corners[i * z.Length + j] = new(y[i], z[j]);
        return corners;
    }
}
