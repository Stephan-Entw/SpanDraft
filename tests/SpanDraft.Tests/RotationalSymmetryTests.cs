using System.Diagnostics;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Sections;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>docs/DESKTOP.md#rotational-symmetry: the shape alone decides, not its kind and not how it is divided. Millimetres.</summary>
[Collection("Timing")]
public sealed class RotationalSymmetryTests
{
    private static Length Mm(double value) => Length.FromMillimeters(value);
    private static SectionPoint P(double y, double z) => SectionPoint.FromMeters(y * 1e-3, z * 1e-3);

    public static TheoryData<string, int, bool> Forms => new()
    {
        { "rectangle", 2, false }, { "square", 4, false }, { "almost square", 2, false }, { "rectangular tube", 2, false },
        { "square tube", 4, false }, { "I", 2, false }, { "U", 1, false }, { "T", 1, false }, { "angle", 1, false },
        { "circle", 8, true }, { "round tube", 8, true },
    };

    private static IGeometricSectionDefinition Form(string name) => name switch
    {
        "rectangle" => new RectangleSectionGeometry(Mm(40), Mm(80)),
        "square" => new RectangleSectionGeometry(Mm(50), Mm(50)),
        // The dimensions of a form are exact, however little they differ.
        "almost square" => new RectangleSectionGeometry(Mm(50), Mm(50.00001)),
        "rectangular tube" => new RectangularHollowSectionGeometry(Mm(60), Mm(40), Mm(3), Mm(6)),
        "square tube" => new RectangularHollowSectionGeometry(Mm(50), Mm(50), Mm(4), Mm(6)),
        "I" => new ISectionGeometry(Mm(100), Mm(100), Mm(8), Mm(10), Mm(9)),
        "U" => new USectionGeometry(Mm(100), Mm(50), Mm(6), Mm(8), Mm(7)),
        "T" => new TSectionGeometry(Mm(100), Mm(60), Mm(8), Mm(10), Mm(5)),
        "angle" => new AngleSectionGeometry(Mm(60), Mm(60), Mm(6), Mm(6)),
        "circle" => new CircleSectionGeometry(Mm(30)),
        "round tube" => new CircularHollowSectionGeometry(Mm(48), Mm(4)),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory, MemberData(nameof(Forms))]
    public void EveryFormHasItsSymmetryAlsoAsAContour(string name, int folds, bool round)
    {
        var form = Form(name);
        var symmetry = RotationalSymmetry.Of(form);
        Assert.Equal((folds, round), (symmetry.Folds, symmetry.IsRound));
        Assert.Same(symmetry, RotationalSymmetry.Of(form));
        // The coordinates of a contour do not state such a small difference.
        if (name == "almost square") (name, folds) = ("square", 4);
        foreach (var contour in Layouts(form.Geometry))
        {
            symmetry = RotationalSymmetry.Of(contour);
            Assert.Equal((folds, round), (symmetry.Folds, symmetry.IsRound));
        }
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(4, 4)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(8, 8)]
    [InlineData(12, 4)]
    [InlineData(16, 8)]
    public void ARegularPolygonHasTheTurnsThatItsCornersAllow(int corners, int folds)
    {
        foreach (var contour in Layouts(new(Polygon(corners, 40)))) Assert.Equal(folds, RotationalSymmetry.Of(contour).Folds);
    }

    [Fact]
    public void WhatBreaksTheShapeBreaksTheSymmetry()
    {
        SectionContour Outer() => Polygon(4, 60);
        SectionContour Hole(double y, double z, double radius = 5) => Circle(y, z, radius);
        int Folds(SectionContour outer, params SectionContour[] holes) => RotationalSymmetry.Of(new ContourSectionDefinition(new(outer, holes))).Folds;

        Assert.Equal(4, Folds(Outer(), Hole(0, 0)));
        Assert.Equal(4, Folds(Outer(), Hole(20, 0), Hole(0, 20), Hole(-20, 0), Hole(0, -20)));
        Assert.Equal(2, Folds(Outer(), Hole(20, 0), Hole(-20, 0)));
        // 5² · 20² = 4² · 25²: the second moments are equal in every direction, and only the shape shows the difference.
        var balanced = new ContourSectionDefinition(new(Outer(), [Hole(20, 0), Hole(-20, 0), Hole(0, 25, 4), Hole(0, -25, 4)]));
        Assert.Equal(balanced.GeometryProperties.Iy.MetersToTheFourth, balanced.GeometryProperties.Iz.MetersToTheFourth, 1e-18);
        Assert.Equal(2, RotationalSymmetry.Of(balanced).Folds);
        Assert.Equal(1, Folds(Outer(), Hole(20, 0), Hole(0, 20), Hole(-20, 0)));
        Assert.Equal(1, Folds(Outer(), Hole(1, 0)));
        // The resolution is relative to the size: 0.0085 mm here.
        Assert.Equal(4, Folds(Outer(), Hole(20.005, 0), Hole(0, 20), Hole(-20.005, 0), Hole(0, -20)));
        Assert.Equal(2, Folds(Outer(), Hole(20.02, 0), Hole(0, 20), Hole(-20.02, 0), Hole(0, -20)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(30)]
    [InlineData(80)]
    public void TheOpeningOfARingIsNoticedHoweverNarrowItIs(double degrees)
    {
        // Between points of the turned ring the arc of the ring is close on both sides of the opening, but not in it.
        double half = degrees * Math.PI / 360;
        SectionPoint At(double radius, double angle) => P(radius * Math.Cos(angle), radius * Math.Sin(angle));
        SectionPoint a = At(40, half), b = At(40, -half), c = At(36, -half), d = At(36, half);
        var ring = new SectionContour([new SectionArc(P(0, 0), a, b, ArcDirection.Counterclockwise), new SectionLine(b, c),
            new SectionArc(P(0, 0), c, d, ArcDirection.Clockwise), new SectionLine(d, a)]);
        foreach (var contour in Layouts(new(ring))) Assert.Equal(1, RotationalSymmetry.Of(contour).Folds);
        // Two halves of a ring are symmetric again, but only the ring as a whole is round.
        var symmetry = RotationalSymmetry.Of(new ContourSectionDefinition(new(Circle(0, 0, 40), [Circle(0, 0, 36)])));
        Assert.True(symmetry.IsRound);
    }

    [Fact]
    public void AClosedPocketOppositeOfAnOpenSlotIsNoSymmetry()
    {
        // The skin over the pocket is thinner than the resolution, so the walls of slot and pocket match. The mouth of the slot
        // does not: the outer arc runs over it, and it is close on both sides.
        const double radius = 40, half = .05, depth = 30, skin = .002;
        SectionPoint At(double angle) => P(radius * Math.Cos(angle), radius * Math.Sin(angle));
        SectionPoint a = At(half), joint = At(1.7), b = At(-half);
        double z = radius * Math.Sin(half), y = radius * Math.Cos(half);
        var outer = new SectionContour([new SectionArc(P(0, 0), a, joint, ArcDirection.Counterclockwise), new SectionArc(P(0, 0), joint, b, ArcDirection.Counterclockwise),
            new SectionLine(b, P(depth, -z)), new SectionLine(P(depth, -z), P(depth, z)), new SectionLine(P(depth, z), a)]);
        SectionPoint c = P(-y + skin, z), d = P(-y + skin, -z);
        var pocket = new SectionContour([new SectionLine(c, P(-depth, z)), new SectionLine(P(-depth, z), P(-depth, -z)), new SectionLine(P(-depth, -z), d),
            new SectionArc(P(skin, 0), d, c, ArcDirection.Clockwise)]);
        Assert.Equal(1, RotationalSymmetry.Of(new ContourSectionDefinition(new(outer, [pocket]))).Folds);
    }

    [Fact]
    public void AnEccentricHoleIsNotRound()
    {
        Assert.True(Round(0) && Round(.002));
        Assert.False(Round(.05) || Round(1));
        static bool Round(double offset) => RotationalSymmetry.Of(new ContourSectionDefinition(new(Circle(0, 0, 40), [Circle(offset, 0, 30)]))).IsRound;
    }

    [Fact]
    public void TheAnglesOfASymmetryAreItsMultiples()
    {
        var two = RotationalSymmetry.Of(Form("rectangle"));
        var four = RotationalSymmetry.Of(Form("square"));
        var none = RotationalSymmetry.Of(Form("T"));
        Assert.True(two.Contains(Math.PI) && two.Contains(-Math.PI) && two.Contains(0) && !two.Contains(Math.PI / 2));
        Assert.True(four.Contains(-Math.PI / 2) && !four.Contains(Math.PI / 4));
        Assert.True(none.Contains(0) && none.Contains(Math.Tau) && !none.Contains(Math.PI) && !none.Contains(1e-9));
        Assert.True(RotationalSymmetry.Of(Form("circle")).Contains(.3));
    }

    [Fact]
    public void ALargeDividedContourIsDecidedAtOnce()
    {
        var points = Enumerable.Range(0, 3000).Select(i => Math.Tau * i / 3000).Select(t => (Radius: 40 + 4 * Math.Cos(8 * t), t))
            .Select(p => P(p.Radius * Math.Cos(p.t), p.Radius * Math.Sin(p.t))).ToArray();
        var section = new ContourSectionDefinition(new(new SectionContour(points.Select((p, i) => new SectionLine(p, points[(i + 1) % points.Length])))));
        var watch = Stopwatch.StartNew();
        Assert.Equal(8, RotationalSymmetry.Of(section).Folds);
        TestContext.Current.TestOutputHelper!.WriteLine($"{watch.ElapsedMilliseconds} ms");
        Assert.InRange(watch.ElapsedMilliseconds, 0, 2000);
    }

    // The same shape as contours that share neither start, direction, division, position nor exact coordinates.
    private static IEnumerable<ContourSectionDefinition> Layouts(SectionGeometry geometry)
    {
        ContourSectionDefinition Make(Func<SectionContour, SectionContour> change) =>
            new(new(change(geometry.OuterContour), geometry.Holes.Select(change)));
        yield return Make(contour => contour);
        yield return Make(contour => contour.Reversed());
        yield return Make(contour => new([.. contour.Segments.Skip(1), contour.Segments[0]]));
        // Every line in two unequal parts, each at another place.
        yield return Make(contour => new(contour.Segments.SelectMany((segment, i) =>
        {
            if (segment is SectionArc) return new[] { segment };
            double part = .2 + .13 * (i % 5);
            var joint = SectionPoint.FromMeters(segment.Start.Y.Meters + part * (segment.End.Y.Meters - segment.Start.Y.Meters),
                segment.Start.Z.Meters + part * (segment.End.Z.Meters - segment.Start.Z.Meters));
            return new SectionSegment[] { new SectionLine(segment.Start, joint), new SectionLine(joint, segment.End) };
        })));
        foreach (var (angle, y, z) in new[] { (.3, 0.0, 0.0), (0, 1650, -820), (1.1, 300, 40) })
        {
            SectionPoint Place(SectionPoint p) => SectionPoint.FromMeters(
                p.Y.Meters * Math.Cos(angle) - p.Z.Meters * Math.Sin(angle) + y * 1e-3, p.Y.Meters * Math.Sin(angle) + p.Z.Meters * Math.Cos(angle) + z * 1e-3);
            yield return Make(contour => new(contour.Segments.Select(segment => segment is SectionArc arc
                ? new SectionArc(Place(arc.Center), Place(arc.Start), Place(arc.End), arc.Direction)
                : (SectionSegment)new SectionLine(Place(segment.Start), Place(segment.End)))));
        }
        // A drawing with three decimals. An arc with rounded ends would no longer be one.
        if (geometry.OuterContour.Segments.Concat(geometry.Holes.SelectMany(hole => hole.Segments)).Any(segment => segment is SectionArc)) yield break;
        SectionPoint Rounded(SectionPoint p) => SectionPoint.FromMeters(Math.Round(p.Y.Meters, 6), Math.Round(p.Z.Meters, 6));
        yield return Make(contour => new(contour.Segments.Select(segment => new SectionLine(Rounded(segment.Start), Rounded(segment.End)))));
    }

    private static SectionContour Polygon(int corners, double radius)
    {
        var points = Enumerable.Range(0, corners).Select(i => Math.Tau * i / corners + Math.PI / corners)
            .Select(t => P(radius * Math.Cos(t), radius * Math.Sin(t))).ToArray();
        return new(points.Select((p, i) => new SectionLine(p, points[(i + 1) % corners])));
    }

    private static SectionContour Circle(double y, double z, double radius) =>
        new([new SectionArc(P(y, z), P(y + radius, z), P(y + radius, z), ArcDirection.Counterclockwise)]);
}
