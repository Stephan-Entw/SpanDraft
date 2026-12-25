using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// docs/CAD_IMPORT.md#orientation-of-the-drawing: a turned or mirrored section has the properties of a section that was drawn in
/// that position, and inverse steps lead back to exactly the section of the file.
/// </summary>
public sealed class CadOrientationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Lines as (x1, y1, x2, y2), arcs as (centre, radius, start and end angle in degrees, counter-clockwise), circles without angles.
    private abstract record Element;
    private sealed record Line(double X1, double Y1, double X2, double Y2) : Element;
    private sealed record Arc(double X, double Y, double Radius, double From, double To) : Element;
    private sealed record Circle(double X, double Y, double Radius) : Element;

    private static readonly Dictionary<string, Element[]> Profiles = new()
    {
        ["rectangle"] = [new Line(0, 0, 60, 0), new Line(60, 0, 60, 40), new Line(60, 40, 0, 40), new Line(0, 40, 0, 0)],
        ["triangle"] = [new Line(5, 3, 90, 3), new Line(90, 3, 20, 50), new Line(20, 50, 5, 3)],
        // An angle with a fillet, a rounded tip and two holes: nothing about it is symmetrical.
        ["angle"] =
        [
            new Line(0, 0, 70, 0), new Line(70, 0, 70, 10), new Line(70, 10, 18, 10), new Arc(18, 18, 8, 180, 270), new Line(10, 18, 10, 95),
            new Arc(5, 95, 5, 0, 180), new Line(0, 95, 0, 0), new Circle(50, 5, 2), new Circle(5, 60, 1.5),
        ],
        ["tube"] = [new Circle(20, 30, 25), new Circle(23, 28, 15)],
    };

    public static TheoryData<string, string, bool> Orientations()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (string profile in Profiles.Keys)
            foreach (string degrees in new[] { "0", "90", "180", "270", "30", "-30", "17.35", "123.456789", "359.999" })
                foreach (bool mirrored in new[] { false, true })
                    data.Add(profile, degrees, mirrored);
        return data;
    }

    [Theory]
    [MemberData(nameof(Orientations))]
    public void ATurnedSectionEqualsTheOneDrawnInThatPosition(string profile, string degrees, bool mirrored)
    {
        decimal angle = decimal.Parse(degrees, System.Globalization.CultureInfo.InvariantCulture);
        var orientation = (mirrored ? CadOrientation.Original.MirrorSideways() : CadOrientation.Original).Turn(angle);
        var source = Import(Profiles[profile]);
        var turned = CadSectionOrientation.Orient(source, orientation);
        // The reference is drawn anew with its own formulas and goes through the whole import.
        var drawn = Import(Drawn(Profiles[profile], (double)angle * Math.PI / 180, mirrored));

        Same(drawn, turned);
        Assert.Equal(source.GeometryProperties.Area.SquareMeters, turned.GeometryProperties.Area.SquareMeters, source.GeometryProperties.Area.SquareMeters * 1e-13);
        Assert.Equal(drawn.Axes.Select(axis => axis.AxisDesignation), turned.Axes.Select(axis => axis.AxisDesignation));
        foreach (var (expected, actual) in drawn.Axes.Zip(turned.Axes))
        {
            Assert.Equal(expected.PositiveSectionModulus.CubicMeters, actual.PositiveSectionModulus.CubicMeters, expected.PositiveSectionModulus.CubicMeters * 1e-10);
            Assert.Equal(expected.NegativeSectionModulus.CubicMeters, actual.NegativeSectionModulus.CubicMeters, expected.NegativeSectionModulus.CubicMeters * 1e-10);
        }
        // The contours keep their elements, radii and direction.
        Assert.Equal(source.Geometry.Holes.Count, turned.Geometry.Holes.Count);
        foreach (var (before, after) in Contours(source).Zip(Contours(turned)))
        {
            Assert.Equal(before.Segments.Count, after.Segments.Count);
            Assert.Equal(Radii(before), Radii(after), (x, y) => Math.Abs(x - y) <= 1e-14);
            Assert.Equal(Math.Sign(SignedArea(before)), Math.Sign(SignedArea(after)));
        }
    }

    [Fact]
    public void InverseStepsLeadBackToTheSectionItselfHoweverOftenTheyAreRepeated()
    {
        var source = Import(Profiles["angle"]);
        (string Name, Func<CadOrientation, CadOrientation>[] Steps)[] ways =
        [
            ("four quarter turns", [Turn(90), Turn(90), Turn(90), Turn(90)]), ("to the right", [Turn(-90), Turn(-90), Turn(-90), Turn(-90)]),
            ("30 and back", [Turn(30), Turn(-30)]), ("a third", [Turn(0.1m), Turn(0.2m), Turn(-0.3m)]), ("odd", [Turn(17.123456789012345678m), Turn(-17.123456789012345678m)]),
            ("sideways", [o => o.MirrorSideways(), o => o.MirrorSideways()]), ("upright", [o => o.MirrorUpright(), o => o.MirrorUpright()]),
            ("both are half a turn", [o => o.MirrorSideways(), o => o.MirrorUpright(), Turn(180)]),
            // After mirroring, a turn is undone by the same turn of the mirrored drawing.
            ("mixed", [Turn(33.3m), o => o.MirrorSideways(), Turn(33.3m), o => o.MirrorSideways()]),
        ];
        foreach (var (name, steps) in ways)
        {
            var orientation = CadOrientation.Original;
            for (int i = 0; i < 100; i++)
                foreach (var step in steps) orientation = step(orientation);
            Assert.True(orientation == CadOrientation.Original && orientation.IsOriginal, $"{name}: {orientation}");
            Assert.Same(source, CadSectionOrientation.Orient(source, orientation));
        }

        static Func<CadOrientation, CadOrientation> Turn(decimal degrees) => orientation => orientation.Turn(degrees);
    }

    [Fact]
    public void AnyMixtureOfStepsActsLikeTheStepsOneAfterAnother()
    {
        var random = new Random(20261225);
        for (int run = 0; run < 200; run++)
        {
            var orientation = CadOrientation.Original;
            double x = random.NextDouble() - .5, y = random.NextDouble() - .5, a = x, b = y;
            for (int i = 0; i < 12; i++)
            {
                decimal degrees = Math.Round((decimal)(random.NextDouble() * 720 - 360), 4);
                switch (random.Next(3))
                {
                    case 0: orientation = orientation.MirrorSideways(); a = -a; break;
                    case 1: orientation = orientation.MirrorUpright(); b = -b; break;
                    default:
                        orientation = orientation.Turn(degrees);
                        var (sine, cosine) = Math.SinCos((double)degrees * Math.PI / 180);
                        (a, b) = (a * cosine - b * sine, a * sine + b * cosine);
                        break;
                }
            }
            var shown = orientation.Apply(x, y);
            Assert.Equal(a, shown.X, 1e-14);
            Assert.Equal(b, shown.Y, 1e-14);
            var back = orientation.Invert(shown.X, shown.Y);
            Assert.Equal(x, back.X, 1e-15);
            Assert.Equal(y, back.Y, 1e-15);
        }
        // Quarter turns exchange coordinates without any rounding.
        Assert.Equal((-.3, .1), CadOrientation.Original.Turn(90).Apply(.1, .3));
        Assert.Equal((.3, .1), CadOrientation.Original.MirrorSideways().Turn(-90).Apply(.1, .3));
    }

    [Theory]
    [InlineData(100, 0, 0, 90)]
    [InlineData(0, -5, 90, 0)]
    [InlineData(3, 3, -45, 45)]
    [InlineData(-3, -3, -45, 45)]
    [InlineData(-3, 3, 45, -45)]
    [InlineData(1000, 1, -0.0572957604145006, 89.9427042395855)]
    [InlineData(1, 1000, -89.9427042395855, 0.0572957604145006)]
    [InlineData(1e15, 0.1, 0, 90)] // no more than the rounding of the coordinates
    public void AnEdgeIsTurnedTheShorterWay(double x, double y, double level, double upright)
    {
        foreach (var (target, expected) in new[] { (false, level), (true, upright) })
        {
            decimal turn = CadOrientation.TurnTo(target, x, y);
            Assert.Equal(expected, (double)turn, 1e-12);
            var orientation = CadOrientation.Original.Turn(turn);
            var (a, b) = orientation.Apply(x, y);
            Assert.InRange(Math.Abs(target ? a : b), 0, turn == 0 ? .1 : (Math.Abs(x) + Math.Abs(y)) * 1e-15);
            // An edge that is in place stays there.
            Assert.Equal(0, CadOrientation.TurnTo(target, a, b));
        }
    }

    [Fact]
    public void AnEdgeWithoutADirectionIsRefused()
    {
        Assert.Throws<ArgumentException>(() => CadOrientation.TurnTo(false, 0, 0));
        Assert.Throws<ArgumentException>(() => CadOrientation.TurnTo(true, double.NaN, 1));
    }

    [Fact]
    public void AnObliquelyDrawnRectangleIsDecoupledOnceItsEdgeIsLevel()
    {
        // The angle has no short decimal number, so the edge is level only within the rounding of its coordinates.
        double angle = Math.Atan2(1, 3);
        var oblique = Import(Drawn(Profiles["rectangle"], angle, false));
        Assert.Equal([SectionAxisDesignation.U, SectionAxisDesignation.V], oblique.Axes.Select(axis => axis.AxisDesignation));
        foreach (bool upright in new[] { false, true })
        {
            var section = CadSectionOrientation.Orient(oblique, CadOrientation.Original.Turn(CadOrientation.TurnTo(upright, Math.Cos(angle), Math.Sin(angle))));
            Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], section.Axes.Select(axis => axis.AxisDesignation));
            var (width, height) = upright ? (.04, .06) : (.06, .04);
            Assert.Equal(width * Math.Pow(height, 3) / 12, section.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea.MetersToTheFourth, 1e-19);
            Assert.Equal(height * Math.Pow(width, 3) / 12, section.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea.MetersToTheFourth, 1e-19);
        }
    }

    // The same drawing in another position: first mirrored left to right, then turned about the zero point.
    private static Element[] Drawn(Element[] profile, double angle, bool mirrored)
    {
        return [.. profile.Select(element => element switch
        {
            Line line => (Element)new Line(X(line.X1, line.Y1), Y(line.X1, line.Y1), X(line.X2, line.Y2), Y(line.X2, line.Y2)),
            Arc arc => new Arc(X(arc.X, arc.Y), Y(arc.X, arc.Y), arc.Radius, Angle(mirrored ? arc.To : arc.From), Angle(mirrored ? arc.From : arc.To)),
            Circle circle => new Circle(X(circle.X, circle.Y), Y(circle.X, circle.Y), circle.Radius),
            _ => throw new InvalidOperationException(),
        })];

        double Side(double x) => mirrored ? -x : x;
        double X(double x, double y) => Side(x) * Math.Cos(angle) - y * Math.Sin(angle);
        double Y(double x, double y) => Side(x) * Math.Sin(angle) + y * Math.Cos(angle);
        double Angle(double degrees) => (mirrored ? 180 - degrees : degrees) + angle * 180 / Math.PI;
    }

    private static ContourSectionDefinition Import(Element[] profile)
    {
        var doc = new CadPlacementDocument();
        foreach (var element in profile)
            doc.Add(doc.Model, element switch
            {
                Line line => CadPlacementDocument.Line(line.X1, line.Y1, line.X2, line.Y2),
                Arc arc => new RawArc(new(arc.X, arc.Y, 0), arc.Radius, new(arc.From * Math.PI / 180), new(arc.To * Math.PI / 180), new(0, 0, 1), 0),
                Circle circle => (RawGeometry)new RawCircle(new(circle.X, circle.Y, 0), circle.Radius, new(0, 0, 1), 0),
                _ => throw new InvalidOperationException(),
            });
        var raw = doc.Build();
        var session = CadImportSession.Create(raw, new CadImportParameters(1e-5), Token);
        var decisions = new CadImportDecisions(doc.Model) { Revision = session.Revision, SelectedElements = [.. session.Placement.Entities.Select(entity => entity.Id)] };
        var measured = CadSectionMeasurement.ImportAutomatic(session, decisions, new CadDrawingScale(CadDrawingUnit.Millimeter, 1, 1), new CadPreparationTolerances(1e-7, 1e-7), cancellationToken: Token);
        Assert.True(measured.Section is not null, string.Join(", ", measured.Geometry.Findings));
        return measured.Section!;
    }

    // The import chooses the zero point of a section by its elements, so positions count relative to the section only: the moduli of y
    // and z state how far the centroid is from all four sides.
    private static void Same(ContourSectionDefinition drawn, ContourSectionDefinition turned)
    {
        var expected = GeometryIntegration.Calculate(drawn.Geometry, out var sides);
        var actual = GeometryIntegration.Calculate(turned.Geometry, out var turnedSides);
        double moment = expected.I1.MetersToTheFourth * 1e-10;
        Assert.Equal(expected.Area.SquareMeters, actual.Area.SquareMeters, expected.Area.SquareMeters * 1e-11);
        Assert.Equal(expected.I1.MetersToTheFourth, actual.I1.MetersToTheFourth, moment);
        Assert.Equal(expected.I2.MetersToTheFourth, actual.I2.MetersToTheFourth, moment);
        Assert.Equal(expected.Iy.MetersToTheFourth, actual.Iy.MetersToTheFourth, moment);
        Assert.Equal(expected.Iz.MetersToTheFourth, actual.Iz.MetersToTheFourth, moment);
        Assert.Equal(expected.Iyz.MetersToTheFourth, actual.Iyz.MetersToTheFourth, moment);
        foreach (var (one, other) in new[] { (sides.WyPositive, turnedSides.WyPositive), (sides.WyNegative, turnedSides.WyNegative), (sides.WzPositive, turnedSides.WzPositive), (sides.WzNegative, turnedSides.WzNegative) })
            Assert.Equal(one.CubicMeters, other.CubicMeters, one.CubicMeters * 1e-10);
    }

    private static IEnumerable<SectionContour> Contours(ContourSectionDefinition section) => section.Geometry.Holes.Prepend(section.Geometry.OuterContour);
    private static double[] Radii(SectionContour contour) => [.. contour.Segments.OfType<SectionArc>().Select(arc => arc.Radius.Meters).Order()];

    // The sign is enough: a circle counts by its own direction.
    private static double SignedArea(SectionContour contour) => contour.Segments is [SectionArc only] ? only.SweepRadians
        : contour.Segments.Sum(segment => segment.Start.Y.Meters * segment.End.Z.Meters - segment.End.Y.Meters * segment.Start.Z.Meters);
}
