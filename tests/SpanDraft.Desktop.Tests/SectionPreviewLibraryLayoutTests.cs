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
/// The technical drawing is the original one in every state; the only addition is the second axis pair (u/v dashed) and the angle arc of a
/// valid angle section, drawn identically in the editor and in the library detail pane.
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
        Assert.Equal(plain.Dimensions.Select(d => (d.Key, d.Content.PlainText, d.TextBounds)), layout.Dimensions.Select(d => (d.Key, d.Content.PlainText, d.TextBounds)));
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
    private static readonly (Size Size, bool Compact)[] Canvases = [(new(353, 208), false), (new(337, 170), false), (new(236.2, 198.4), true)];

    [Theory]
    [InlineData(80, 80, .5, .5, null)]
    [InlineData(10, 200, .5, .5, null)]     // the caption is wider than the profile: it lies below the extension lines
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
        foreach (var (size, compact) in Canvases)
        {
            SectionPreviewDrawingLayout At(double available) => SectionPreviewDrawingLayout.Create(geometry, new Size(size.Width, available), unit,
                text => new Size(text.PlainText.Length * 6, 15.6), compact, bothAxisPairs: !compact);
            var (layout, offset) = compact ? (At(size.Height), 0) : SectionPreviewDrawingLayout.Fit(At, size.Height);
            string context = $"{width}×{height} {unit.Symbol} {size}";
            Assert.Equal(new[] { "b", "h" }, layout.Dimensions.Select(d => d.Key).Order());
            var content = layout.ContentBounds().Translate(new Vector(0, offset));
            Assert.True(new Rect(size).Inflate(.51).Contains(content), $"{context}: {content}");
            // The report sketch hides the axes.
            var axes = compact ? [] : layout.Axes.Concat(layout.PrincipalAxes).ToArray();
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
    public void TheReportKeepsTheCaptionOfTheWidthBelowItsExtensionLines(SectionEditorType type)
    {
        // Tall and narrow: the height limits the drawing, so nothing is left below the caption by chance.
        var values = Full(type);
        if (values.ContainsKey("h")) { values["b"] = .04; values["h"] = .1; }
        var layout = SectionPreviewDrawingLayout.Create(SectionPreviewGeometryResolver.Resolve(type, values), new Size(236.2, 198.4),
            UnitCatalog.Millimeter, text => new Size(text.PlainText.Length * 6, 15.6), compact: true);
        var width = layout.Dimensions.Single(d => d.Key is "b" or "d" or "D");
        Assert.Equal(6, width.TextBounds.Top - width.Lines[2].Start.Y, 8);
        Assert.All(width.Lines, line => Assert.True(Math.Max(line.Start.Y, line.End.Y) < width.TextBounds.Top));
        Assert.True(width.TextBounds.Bottom <= 198.4 - 4 + 1e-8);
    }

    private static bool Crosses(Point start, Point end, Rect rect) =>
        Enumerable.Range(0, 401).Any(i => rect.Deflate(.1).Contains(start + (end - start) * (i / 400d)));
}
