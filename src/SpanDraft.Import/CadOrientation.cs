using System.Globalization;

namespace SpanDraft.Import;

/// <summary>
/// How a drawing is turned and mirrored against the file: first mirrored left to right or not, then turned
/// counter-clockwise. Every sequence of turns and mirrorings is one such orientation. The angle is kept in decimal
/// degrees, so it is added without rounding: inverse steps cancel exactly, however often they are repeated.
/// </summary>
public sealed record CadOrientation
{
    // Fine enough for every angle a drawing can contain, and coarse enough for exact sums within the 28 digits of a decimal.
    private const int Digits = 18;
    private readonly double cosine, sine;

    private CadOrientation(decimal degrees, bool isMirrored)
    {
        degrees = decimal.Round(degrees % 360, Digits);
        Degrees = degrees < 0 ? degrees + 360 : degrees;
        IsMirrored = isMirrored;
        IsOriginal = Degrees == 0 && !isMirrored;
        // Quarter turns are exact, and all other angles are as accurate as the smallest one.
        int quarters = (int)decimal.Round(Degrees / 90, MidpointRounding.AwayFromZero);
        var (s, c) = Math.SinCos((double)(Degrees - 90 * quarters) * Math.PI / 180);
        (cosine, sine) = (quarters % 4) switch { 0 => (c, s), 1 => (-s, c), 2 => (-c, -s), _ => (s, -c) };
    }

    /// <summary>The orientation of the file.</summary>
    public static CadOrientation Original { get; } = new(0, false);

    /// <summary>The counter-clockwise turn after the mirroring, at least 0 and less than 360 degrees.</summary>
    public decimal Degrees { get; }
    public bool IsMirrored { get; }
    public bool IsOriginal { get; }

    /// <summary>Turns what is shown counter-clockwise.</summary>
    public CadOrientation Turn(decimal degrees) => new(Degrees + decimal.Round(degrees % 360, Digits), IsMirrored);

    /// <summary>Exchanges left and right of what is shown.</summary>
    public CadOrientation MirrorSideways() => new(-Degrees, !IsMirrored);

    /// <summary>Exchanges top and bottom of what is shown.</summary>
    public CadOrientation MirrorUpright() => new(180 - Degrees, !IsMirrored);

    /// <summary>The direction of the file as it is shown.</summary>
    public (double X, double Y) Apply(double x, double y)
    {
        if (IsMirrored) x = -x;
        return (cosine * x - sine * y, sine * x + cosine * y);
    }

    /// <summary>The direction of the file that is shown in the given direction.</summary>
    public (double X, double Y) Invert(double x, double y)
    {
        double along = cosine * x + sine * y;
        return (IsMirrored ? -along : along, cosine * y - sine * x);
    }

    /// <summary>
    /// The shortest turn that makes a line of the given shown direction level, or upright. A line in between is turned
    /// counter-clockwise. Zero if it differs by no more than the rounding of the coordinates it was drawn with.
    /// </summary>
    /// <exception cref="ArgumentException">The direction has no length or is not finite.</exception>
    public static decimal TurnTo(bool upright, double x, double y)
    {
        double length = Math.Max(Math.Abs(x), Math.Abs(y));
        if (!double.IsFinite(length) || length == 0) throw new ArgumentException("The line has no direction.", nameof(x));
        (x, y) = (x / length, y / length);
        // The line has no sense of direction. Its angle against the target lies within a quarter turn on either side.
        if (upright) (x, y) = (y, -x);
        if (x < 0) (x, y) = (-x, -y);
        double turn = -Math.Atan2(y, x) * 180 / Math.PI;
        const double rounding = 1e-10;
        if (Math.Abs(turn) <= rounding) return 0;
        if (90 - Math.Abs(turn) <= rounding) return 90;
        // The conversion of a double keeps 15 digits only. Its text has all of them.
        return decimal.Round(decimal.Parse(turn.ToString("F20", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture), Digits);
    }
}
