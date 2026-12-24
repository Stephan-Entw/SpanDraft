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

    [Theory]
    [InlineData(100, 60, 50, 30, null)]
    [InlineData(100, 60, 54, 27, null)]    // the centroid moves the axes, never the profile
    [InlineData(400, 20, 200, 10, null)]
    [InlineData(20, 400, 10, 200, null)]
    [InlineData(80, 80, 25, 25, -.7)]      // principal axes with their captions and the angle arc
    [InlineData(60, 100, 18, 60, .35)]
    public void ADrawingWithoutDimensionsPutsTheProfileInTheMiddleAndKeepsTheAxesInside(double width, double height, double y, double z, double? angle)
    {
        PreviewSegment[] outline = [new(new(0, 0), new(width, 0)), new(new(width, 0), new(width, height)),
            new(new(width, height), new(0, height)), new(new(0, height), new(0, 0))];
        var geometry = new SectionPreviewGeometry(SectionEditorType.Manual, width, height, [outline],
            new Dictionary<string, PreviewDimension>(), new Point(y, z), angle) { IsContour = true };
        SectionPreviewDrawingLayout Create(Size size, Thickness margins) => SectionPreviewDrawingLayout.Create(geometry, size,
            UnitCatalog.Millimeter, text => new Size(text.PlainText.Length * 7, 14), bothAxisPairs: true, margins: margins);
        var margins = SectionPreviewDrawingLayout.CenteredMargins(Create, 8);
        foreach (var size in new[] { new Size(318, 182), new Size(318, 220), new Size(354, 220) })
        {
            var layout = Create(size, margins);
            Assert.Equal(size.Width / 2, layout.ProfileBounds.Center.X, 6);
            Assert.Equal(size.Height / 2, layout.ProfileBounds.Center.Y, 6);
            var content = layout.ContentBounds();
            Assert.True(new Rect(size).Contains(content), $"{size}: {content}");
            // The room is used: the profile reaches the margins in one direction.
            Assert.True(Math.Abs(layout.ProfileBounds.Width - (size.Width - margins.Left - margins.Right)) < .01
                || Math.Abs(layout.ProfileBounds.Height - (size.Height - margins.Top - margins.Bottom)) < .01);
        }
    }
}
