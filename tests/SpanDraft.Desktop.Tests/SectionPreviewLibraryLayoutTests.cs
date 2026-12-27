using Avalonia;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting.Notation;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// The library, the editor and the report show one drawing with the same arrangement of the dimensions. The application adds the second
/// axis pair (u/v dashed) and the angle arc of a valid angle section.
/// </summary>
public sealed class SectionPreviewLibraryLayoutTests
{
    private static Length Mm(double v) => Length.FromMillimeters(v);
    private static SectionPreviewDrawingLayout Layout(SectionPreviewGeometry geometry, bool bothAxisPairs) =>
        SectionPreviewDrawingLayout.Create(geometry, new Size(356, 300), UnitCatalog.Millimeter,
            text => new Size(text.PlainText.Length * 7, 14), bothAxisPairs: bothAxisPairs);

    private static SectionPreviewGeometry Preview(SectionEditorType type, IParametricSectionDefinition section) =>
        SectionPreviewGeometryResolver.FromSection(type, SectionDefinitionViewModel.PresetValues(section), section);

    public static TheoryData<SectionEditorType> Forms => new()
    {
        SectionEditorType.Rectangle, SectionEditorType.RectangularHollow, SectionEditorType.Circle, SectionEditorType.CircularHollow,
        SectionEditorType.ISection, SectionEditorType.USection, SectionEditorType.TSection, SectionEditorType.Angle
    };

    private static Dictionary<string, double> Full(SectionEditorType type) => SectionPreviewGeometryResolver.ParameterKeys(type)
        .ToDictionary(k => k, k => k switch { "b" or "h" or "d" or "D" => .08, "r" => .004, _ => .008 });

    private static object[] Signature(SectionPreviewDrawingLayout layout) =>
        [.. layout.Dimensions.Select(d => (d.Key, d.Content.PlainText, d.TextBounds)).Cast<object>(), .. layout.Axes.Select(a => (a.Axis, a.Start, a.End, a.LabelBounds)).Cast<object>()];

    [Theory]
    [MemberData(nameof(Forms))]
    public void EveryFormKeepsAllItsDimensionsAndTheSecondAxisPairChangesNothingOfTheOriginalDrawing(SectionEditorType type)
    {
        var geometry = SectionPreviewGeometryResolver.Resolve(type, Full(type));
        var original = Layout(geometry, bothAxisPairs: false);
        var extended = Layout(geometry, bothAxisPairs: true);
        Assert.Equal(SectionPreviewGeometryResolver.ParameterKeys(type).Order(), original.Dimensions.Select(d => d.Key).Order());
        Assert.Equal(Signature(original), Signature(extended));
        Assert.Empty(extended.PrincipalAxes); Assert.Null(extended.AngleArc);   // no valid angle geometry: nothing to add
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void TheTemplateOfANewSectionNamesEveryDimensionBySymbolAndShowsNoValue(SectionEditorType type)
    {
        var layout = Layout(SectionPreviewGeometryResolver.Resolve(type, new Dictionary<string, double>()), bothAxisPairs: true);
        Assert.Equal(SectionPreviewGeometryResolver.ParameterKeys(type).Order(), layout.Dimensions.Select(d => d.Key).Order());
        Assert.All(layout.Dimensions, d => { Assert.DoesNotContain(d.Content.PlainText, c => char.IsDigit(c)); Assert.DoesNotContain("=", d.Content.PlainText); });
    }

    [Theory]
    [InlineData(60, 40, 6, 0)]   // axis 1 above +y
    [InlineData(40, 60, 6, 0)]   // the mirrored leg order flips the sign of the angle
    [InlineData(60, 40, 6, 4)]   // with a radius: the detail dimensions are drawn too
    public void AValidAngleAddsBothAxisPairsAndTheArcOfTheSignedAngleWithoutTouchingTheDimensions(double b, double h, double t, double r)
    {
        var section = new AngleSectionGeometry(Mm(b), Mm(h), Mm(t), Mm(r));
        var alpha = section.GeometryProperties.PrincipalAxisAngleRadians;
        var geometry = Preview(SectionEditorType.Angle, section);
        var layout = Layout(geometry, bothAxisPairs: true);
        var plain = Layout(geometry, bothAxisPairs: false);
        Assert.Equal(2, layout.PrincipalAxes.Count);
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], layout.Axes.Select(a => a.Axis));
        // Only the radius shares its corner with the axes and keeps clear of whichever are drawn.
        Assert.Equal(plain.Dimensions.Where(d => d.Key != "r").Select(d => (d.Key, d.Content.PlainText, d.TextBounds)),
            layout.Dimensions.Where(d => d.Key != "r").Select(d => (d.Key, d.Content.PlainText, d.TextBounds)));
        var arc = Assert.IsType<PreviewDrawingArc>(layout.AngleArc);
        // The arc ends on the drawn +u axis; screen y points down, so a positive angle ends above the centre.
        Vector toEnd = arc.End - arc.Center; toEnd /= toEnd.Length;
        Assert.Equal(Math.Cos(alpha), toEnd.X, 9);
        Assert.Equal(-Math.Sin(alpha), toEnd.Y, 9);
        Assert.Equal(alpha > 0, arc.CounterClockwise);
        var u = layout.PrincipalAxes.Single(a => a.Axis == SectionAxisDesignation.U);
        Vector uDirection = u.End - u.Start; uDirection /= uDirection.Length;
        Assert.Equal(toEnd.X, uDirection.X, 9); Assert.Equal(toEnd.Y, uDirection.Y, 9);
        // The added captions keep clear of every dimension text.
        var added = layout.PrincipalAxes.Select(a => a.LabelBounds).Append(arc.LabelBounds);
        Assert.All(added, rect => Assert.DoesNotContain(layout.Dimensions, d => d.TextBounds.Intersects(rect)));
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void FittingUsesTheMarginsForALargerProfileAndKeepsTheContentInside(SectionEditorType type)
    {
        var geometry = SectionPreviewGeometryResolver.Resolve(type, Full(type));
        SectionPreviewDrawingLayout At(double height) => SectionPreviewDrawingLayout.Create(geometry, new Size(356, height),
            UnitCatalog.Millimeter, text => new Size(text.PlainText.Length * 7, 14), bothAxisPairs: true);
        var plain = At(190);
        var (fitted, offset) = SectionPreviewDrawingLayout.Fit(At, 190);
        var content = fitted.ContentBounds().Translate(new Vector(0, offset));
        Assert.True(fitted.Scale >= plain.Scale);
        Assert.InRange(content.Top, -.01, 190);
        Assert.InRange(content.Bottom, 0, 190.01);
        // Once the width limits the drawing, more height does not enlarge it.
        Assert.Equal(At(900).Scale, At(1800).Scale, 9);
    }

    // ---- outer dimensions of contours ---------------------------------------------------------------------------------

    /// <summary>The library pane, its smallest drawing and the report sketch.</summary>
    private static readonly (Size Size, bool Report)[] Canvases = [(new(353, 208), false), (new(337, 170), false), (new(236.2, 198.4), true)];

    [Theory]
    [InlineData(80, 80, .5, .5, null)]
    [InlineData(10, 200, .5, .5, null)]     // the caption is wider than the profile: it stands beside the extension lines
    [InlineData(40, 100, .5, .5, null)]
    [InlineData(200, 10, .5, .5, null)]
    [InlineData(1234.567, 987.654, .5, .5, null)]
    [InlineData(60, 80, .25, .3, .5)]       // principal axes with their captions and the angle arc
    [InlineData(80, 60, .7, .6, -.785)]
    [InlineData(80, 80, .2, .8, 1.2)]
    public void TheOuterDimensionsOfAContourStayInsideAndClearOfEverythingElse(double width, double height, double y, double z, double? angle)
    {
        var plate = new ContourSectionDefinition(new RectangleSectionGeometry(Mm(width), Mm(height)).Geometry);
        var geometry = SectionPreviewGeometryResolver.FromSection(plate) with
        { Centroid = new Point(width * y / 1000, height * z / 1000), PrincipalAngle = angle };
        foreach (var unit in new[] { UnitCatalog.Millimeter, UnitCatalog.Meter, UnitCatalog.Inch })
        foreach (var (size, report) in Canvases)
        {
            SectionPreviewDrawingLayout At(double available) => SectionPreviewDrawingLayout.Create(geometry, new Size(size.Width, available), unit,
                text => new Size(text.PlainText.Length * 6, 15.6), bothAxisPairs: !report);
            var (layout, offset) = report ? (At(size.Height), 0) : SectionPreviewDrawingLayout.Fit(At, size.Height);
            string context = $"{width}×{height} {unit.Symbol} {size}";
            Assert.Equal(new[] { "b", "h" }, layout.Dimensions.Select(d => d.Key).Order());
            var content = layout.ContentBounds().Translate(new Vector(0, offset));
            Assert.True(new Rect(size).Inflate(.51).Contains(content), $"{context}: {content}");
            // The report sketch hides the axes.
            var axes = report ? [] : layout.Axes.Concat(layout.PrincipalAxes).ToArray();
            foreach (var dimension in layout.Dimensions)
            {
                var text = dimension.TextBounds;
                Assert.False(text.Intersects(layout.ProfileBounds), $"{context}: {dimension.Key} on the profile");
                Assert.All(layout.Dimensions.Where(d => d != dimension), d => Assert.False(d.TextBounds.Intersects(text), $"{context}: captions"));
                // Its own lines count as well: a caption can be wider than the profile.
                Assert.All(layout.Dimensions.SelectMany(d => d.Lines), line => Assert.False(Crosses(line.Start, line.End, text), $"{context}: line through {dimension.Key}"));
                Assert.All(axes, axis => Assert.False(axis.LabelBounds.Intersects(text) || Crosses(axis.Start, axis.End, text), $"{context}: axis {axis.Axis} at {dimension.Key}"));
            }
        }
    }

    [Fact]
    public void AContourIsDrawnWhereTheEqualRectangleIsDrawn()
    {
        var section = new RectangleSectionGeometry(Mm(80), Mm(80));
        var expected = Layout(Preview(SectionEditorType.Rectangle, section), bothAxisPairs: true);
        var actual = Layout(SectionPreviewGeometryResolver.FromSection(new ContourSectionDefinition(section.Geometry)), bothAxisPairs: true);
        Assert.Equal(expected.ProfileBounds, actual.ProfileBounds);
        Assert.Equal(Signature(expected), Signature(actual));
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void EveryWidthCaptionStandsAboveItsLine(SectionEditorType type)
    {
        foreach (double slenderness in new[] { .1, .4, 1, 2.5 })
        foreach (var (size, report) in Canvases)
        {
            var values = Full(type);
            if (values.ContainsKey("h")) { values["h"] = .1; values["b"] = .1 * slenderness; foreach (string key in new[] { "t", "tw", "tf", "r" }.Where(values.ContainsKey)) values[key] = .002; }
            var layout = Fitted(SectionPreviewGeometryResolver.Resolve(type, values), size, report, UnitCatalog.Millimeter);
            var width = layout.Dimensions.Single(d => d.Key is "b" or "d" or "D");
            string context = $"{type} {slenderness} {size}";
            Assert.True(width.TextBounds.Bottom < width.Lines[2].Start.Y, context);
            Assert.True(new Rect(0, 0, size.Width, 1000).Contains(width.TextBounds), context);
            // Not between its extension lines unless it fits there.
            Assert.All(width.Lines, line => Assert.False(Crosses(line.Start, line.End, width.TextBounds), context));
            if (type == SectionEditorType.TSection) continue;
            Assert.True(width.TextBounds.Top > layout.ProfileBounds.Bottom, context);
            Assert.True(width.TextBounds.Left >= layout.ProfileBounds.Left && width.TextBounds.Right <= layout.ProfileBounds.Right
                || width.TextBounds.Left > layout.ProfileBounds.Right, context);
        }
    }

    // ---- clear captions of parametric forms ---------------------------------------------------------------------------

    private static SectionPreviewDrawingLayout Fitted(IParametricSectionDefinition section, Size size, bool report, UnitDefinition unit) =>
        Fitted(SectionPreviewGeometryResolver.Of(section)!, size, report, unit);

    private static SectionPreviewDrawingLayout Fitted(SectionPreviewGeometry geometry, Size size, bool report, UnitDefinition unit, double character = 6)
    {
        SectionPreviewDrawingLayout At(double available) => SectionPreviewDrawingLayout.Create(geometry,
            new Size(size.Width, available), unit, text => new Size(text.PlainText.Length * character, 15.6), bothAxisPairs: !report);
        return report ? At(size.Height) : SectionPreviewDrawingLayout.Fit(At, size.Height).Layout;
    }

    [Theory]
    [InlineData(80, 60, 6, 8, 4)]
    [InlineData(60, 60, 7, 7, 0)]
    [InlineData(100, 100, 11, 11, 11)]
    [InlineData(40, 40, 5, 5, 2)]
    [InlineData(140, 73, 4.7, 6.9, 7)]
    [InlineData(200, 100, 5, 10, 0)]
    [InlineData(300, 300, 11, 19, 27)]
    [InlineData(80, 32, 5.6, 9.6, 0)]       // so narrow that a radius leader could run through the arrow of y
    [InlineData(60, 120, 8, 10, 5)]         // a thick, wide flange: the axis lies directly below it
    public void ATSectionNamesItsAxesAtTheirArrowsAndKeepsEveryCaptionClear(double h, double b, double tw, double tf, double r)
    {
        foreach (var unit in new[] { UnitCatalog.Millimeter, UnitCatalog.Inch })
        foreach (var (size, report) in Canvases)
        {
            var layout = Fitted(new TSectionGeometry(Mm(h), Mm(b), Mm(tw), Mm(tf), Mm(r)), size, report, unit);
            string context = $"{h}×{b} {unit.Symbol} {size}";
            PreviewDrawingAxis y = layout.Axes[0], z = layout.Axes[1];
            Assert.Equal(y.End.Y, y.LabelBounds.Center.Y, 8);
            Assert.Equal(y.End.X + 10, y.LabelBounds.Center.X, 8);
            // The width lies above the arrow of z, so its name stands beside the arrow.
            Assert.True(z.LabelBounds.Left > z.ArrowBounds.Right && z.LabelBounds.Top > layout.Dimensions.Single(d => d.Key == "b").Lines[2].Start.Y, context);
            var leader = layout.Dimensions.Single(d => d.Key == "r").Lines[0];
            Assert.All(layout.Axes, axis => Assert.False(Crosses(leader.Start, leader.End, axis.ArrowBounds), $"{context}: radius leader through the arrow of {axis.Axis}"));
            Assert.All(layout.Dimensions.SelectMany(d => d.Arrows), arrow => Assert.DoesNotContain(layout.Axes, axis => axis.ArrowBounds.Intersects(arrow.Bounds)));
            var captions = layout.Dimensions.Select(d => (Key: d.Key, Bounds: d.TextBounds)).Concat(layout.Axes.Select(a => (Key: a.Axis.ToString(), Bounds: a.LabelBounds))).ToArray();
            foreach (var (key, bounds) in captions)
            {
                Assert.All(captions.Where(c => c.Key != key), c => Assert.False(c.Bounds.Intersects(bounds), $"{context}: {key} on {c.Key}"));
                Assert.All(layout.Dimensions, d =>
                {
                    Assert.All(d.Lines, line => Assert.False(Crosses(line.Start, line.End, bounds), $"{context}: {d.Key} line through {key}"));
                    Assert.All(d.Arrows, arrow => Assert.False(arrow.Bounds.Intersects(bounds), $"{context}: {d.Key} arrow on {key}"));
                });
                Assert.All(layout.Axes, axis => Assert.False(Crosses(axis.Start, axis.End, bounds) || axis.ArrowBounds.Intersects(bounds), $"{context}: axis {axis.Axis} on {key}"));
            }
        }
    }

    [Theory]
    [InlineData(100, 80, 8, 10, true)]
    [InlineData(80, 60, 6, 8, true)]
    [InlineData(100, 100, 11, 11, true)]
    [InlineData(140, 73, 4.7, 6.9, true)]
    [InlineData(60, 120, 8, 10, false)]     // too flat for the report sketch
    public void HeightAndFlangeThicknessOfATSectionStandBesideEachOtherInLibraryAndReport(double h, double b, double tw, double tf, bool fitsReport)
    {
        foreach (var (size, report) in Canvases)
        {
            var layout = Fitted(new TSectionGeometry(Mm(h), Mm(b), Mm(tw), Mm(tf), Mm(0)), size, report, UnitCatalog.Millimeter);
            string context = $"{h}×{b} {size}";
            var flange = layout.Dimensions.Single(d => d.Key == "tf");
            var height = layout.Dimensions.Single(d => d.Key == "h");
            var profile = layout.ProfileBounds;
            Assert.True(flange.Rotated && height.Rotated, context);
            // In the app the profile stands in the middle; the narrow report sketch gives way to the captions on the left.
            if (!report) Assert.Equal(size.Width / 2, profile.Center.X, 8);
            Assert.True(height.TextBounds.Right < height.Lines[2].Start.X && height.Lines[2].Start.X < flange.TextBounds.Left, context);
            Assert.True(flange.TextBounds.Right < flange.Lines[2].Start.X && flange.Lines[2].Start.X < profile.Left, context);
            if (report && !fitsReport)
            {
                Assert.True(flange.TextBounds.Bottom < profile.Top, context);
                continue;
            }
            // Between the extension lines of the height: neither the caption nor its line reaches the lower one.
            Assert.True(flange.TextBounds.Top > flange.Arrows.Max(a => a.Bounds.Bottom), context);
            Assert.True(Math.Max(flange.TextBounds.Bottom, flange.Lines.Max(l => Math.Max(l.Start.Y, l.End.Y))) <= profile.Bottom - 2 + 1e-8, context);
        }
    }

    private static readonly IParametricSectionDefinition[] Profiles =
    [
        new ISectionGeometry(Mm(200), Mm(100), Mm(5.6), Mm(8.5), Mm(12)), new ISectionGeometry(Mm(400), Mm(180), Mm(8.6), Mm(13.5), Mm(21)),
        new ISectionGeometry(Mm(200), Mm(200), Mm(9), Mm(15), Mm(18)), new ISectionGeometry(Mm(200), Mm(100), Mm(20), Mm(20), Mm(10)),
        new USectionGeometry(Mm(200), Mm(75), Mm(8.5), Mm(11.5), Mm(11.5)), new USectionGeometry(Mm(100), Mm(80), Mm(10), Mm(10), Mm(5)),
        new USectionGeometry(Mm(100), Mm(120), Mm(10), Mm(10), Mm(5)), new USectionGeometry(Mm(100), Mm(100), Mm(10), Mm(10), Mm(5)),
        new AngleSectionGeometry(Mm(80), Mm(100), Mm(8), Mm(10)), new AngleSectionGeometry(Mm(100), Mm(100), Mm(10), Mm(5)),
        new AngleSectionGeometry(Mm(120), Mm(100), Mm(10), Mm(5)), new AngleSectionGeometry(Mm(80), Mm(200), Mm(10), Mm(10)),
        new AngleSectionGeometry(Mm(160), Mm(200), Mm(20), Mm(10)), new AngleSectionGeometry(Mm(50), Mm(100), Mm(5), Mm(5)),
        new RectangularHollowSectionGeometry(Mm(80), Mm(100), Mm(5), Mm(5)), new RectangularHollowSectionGeometry(Mm(40), Mm(100), Mm(5), Mm(5)),
        new CircularHollowSectionGeometry(Mm(100), Mm(8)), new TSectionGeometry(Mm(100), Mm(80), Mm(8), Mm(10), Mm(5))
    ];

    /// <summary>The average width of a character in the longest thickness captions; more would not fit the smallest drawing of a channel.</summary>
    private const double AverageCharacter = 5.5;
    private static string Square(IParametricSectionDefinition section) => $"{section.GeometryProperties.Area.SquareMillimeters:0} mm²";

    [Fact]
    public void HeightAndFlangeOrLegThicknessStandBesideEachOtherOnTheLeft()
    {
        foreach (var section in Profiles.Where(p => p is ISectionGeometry or USectionGeometry or AngleSectionGeometry))
        foreach (var (size, report) in Canvases)
        {
            var layout = Fitted(SectionPreviewGeometryResolver.Of(section)!, size, report, UnitCatalog.Millimeter, AverageCharacter);
            string context = $"{section.GetType().Name} {Square(section)} {size}";
            var thickness = layout.Dimensions.Single(d => d.Key == (section is AngleSectionGeometry ? "t" : "tf"));
            var height = layout.Dimensions.Single(d => d.Key == "h");
            Assert.True(thickness.Rotated && height.Rotated, context);
            Assert.True(height.TextBounds.Right < height.Lines[2].Start.X && height.Lines[2].Start.X < thickness.TextBounds.Left, context);
            Assert.True(thickness.TextBounds.Right < thickness.Lines[2].Start.X && thickness.Lines[2].Start.X < layout.ProfileBounds.Left, context);
            // Between the extension lines of the height, clear of its own.
            Assert.True(thickness.TextBounds.Top > layout.ProfileBounds.Top && thickness.TextBounds.Bottom < thickness.Arrows.Min(a => a.Tip.Y), context);
            Assert.All(thickness.Lines, line => Assert.False(Crosses(line.Start, line.End, thickness.TextBounds), context));
        }
    }

    [Fact]
    public void LibraryAndReportArrangeTheDimensionsOfEveryFormAlike()
    {
        foreach (var section in Profiles.Append(new RectangleSectionGeometry(Mm(50), Mm(100))).Append(new CircleSectionGeometry(Mm(100))))
        {
            var library = Arrangement(Fitted(section, Canvases[0].Size, false, UnitCatalog.Millimeter));
            var report = Arrangement(Fitted(section, Canvases[^1].Size, true, UnitCatalog.Millimeter));
            Assert.Equal(library, report);
        }
        // Where the dimension line lies, how far from the profile and how its caption is turned; the scale of the drawings differs.
        static (string, bool, double, double)[] Arrangement(SectionPreviewDrawingLayout layout) => [.. layout.Dimensions.Where(d => d.Key != "r")
            .OrderBy(d => d.Key).Select(d => (d.Key, d.Rotated,
                Math.Round(d.Rotated ? d.Lines[2].Start.X - layout.ProfileBounds.Left : d.Key == "tw" && d.Lines[2].Start.Y < layout.ProfileBounds.Bottom ? 0
                    : d.Lines[2].Start.Y - (d.Lines[2].Start.Y < layout.ProfileBounds.Center.Y ? layout.ProfileBounds.Top : layout.ProfileBounds.Bottom), 6),
                Math.Round(d.Rotated ? d.Lines[2].Start.X - d.TextBounds.Right : d.Lines[2].Start.Y - d.TextBounds.Bottom, 6)))];
    }

    [Fact]
    public void EveryCaptionOfAnAngleAndAChannelKeepsClearOfAllAxesAndLines()
    {
        foreach (var section in Profiles.Where(p => p is USectionGeometry or AngleSectionGeometry))
        foreach (var unit in new[] { UnitCatalog.Millimeter, UnitCatalog.Inch })
        // The smallest drawing of a channel has no room for the long values in inches.
        foreach (var (size, report) in Canvases.Where(c => unit == UnitCatalog.Millimeter || c.Size != Canvases[1].Size))
        {
            var layout = Fitted(SectionPreviewGeometryResolver.Of(section)!, size, report, unit, AverageCharacter);
            string context = $"{section.GetType().Name} {Square(section)} {unit.Symbol} {size}";
            var axes = layout.Axes.Concat(layout.PrincipalAxes).ToArray();
            var captions = layout.Dimensions.Select(d => (d.Key, Bounds: d.TextBounds)).Concat(axes.Select(a => (Key: a.Axis.ToString(), Bounds: a.LabelBounds))).ToList();
            if (layout.AngleArc is { } arc)
            {
                captions.Add(("α", arc.LabelBounds));
                double from = Math.Atan2(arc.Center.Y - arc.End.Y, arc.End.X - arc.Center.X);
                Assert.All(Enumerable.Range(0, 41), i => Assert.DoesNotContain(layout.Dimensions, d => d.TextBounds.Contains(
                    arc.Center + new Vector(Math.Cos(from * i / 40), -Math.Sin(from * i / 40)) * arc.Radius)));
            }
            foreach (var (key, bounds) in captions)
            {
                Assert.All(captions.Where(c => c.Key != key), c => Assert.False(c.Bounds.Intersects(bounds), $"{context}: {key} on {c.Key}"));
                Assert.All(axes, axis => Assert.False(Crosses(axis.Start, axis.End, bounds), $"{context}: axis {axis.Axis} through {key}"));
                Assert.All(layout.Dimensions.SelectMany(d => d.Lines), line => Assert.False(Crosses(line.Start, line.End, bounds), $"{context}: line through {key}"));
            }
            // Every axis keeps its name at one of its ends.
            Assert.All(axes, axis => Assert.True(Math.Min(((Vector)(axis.LabelBounds.Center - axis.End)).Length,
                ((Vector)(axis.LabelBounds.Center - axis.Start)).Length) < 16, $"{context}: name of {axis.Axis}"));
        }
    }

    private static bool Crosses(Point start, Point end, Rect rect) =>
        Enumerable.Range(0, 401).Any(i => rect.Deflate(.1).Contains(start + (end - start) * (i / 400d)));
}
