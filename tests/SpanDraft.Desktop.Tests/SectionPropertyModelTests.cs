using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Sections;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>The shared display basis of list, detail pane and picker: values, axis blocks and summary rules.</summary>
[Collection("Avalonia")]
public sealed class SectionPropertyModelTests
{
    private static Length Mm(double value) => Length.FromMeters(value / 1000);
    private static ResultPresentationOptions Options => ResultPresentationOptions.Default;
    private static SectionPropertiesView View(ISectionDefinition section) =>
        SectionPropertyPresenter.Present(SectionPropertyModel.Of(section), Options);
    private static ManualSectionDefinition Manual(params ManualSectionAxis[] axes) => axes.Length == 1
        ? new(Area.FromSquareMeters(1e-3), axes[0]) : new(Area.FromSquareMeters(1e-3), axes[0], axes[1]);
    private static ManualSectionAxis Axis(SectionAxisDesignation axis, double i, double w) =>
        new(axis, SecondMomentOfArea.FromMetersToTheFourth(i), SectionModulus.FromCubicMeters(w));

    [Fact]
    public void RectangleShowsDifferentAxesAndOneModulusRow()
    {
        using var culture = new UiCultureScope("en-US");
        var view = View(new RectangleSectionGeometry(Mm(70), Mm(100)));
        var block = Assert.Single(view.Blocks);
        Assert.Null(block.Caption);
        Assert.Equal(["y", "z"], block.Headers.Select(h => h.PlainText));
        Assert.Equal(2, block.Rows.Count); // I and W only: W+ = W-
        Assert.All(block.Rows, row => Assert.Equal(2, row.Cells.Count));
    }

    [Fact]
    public void SquareAndCircleMergeIntoOneAxisColumn()
    {
        using var culture = new UiCultureScope("en-US");
        foreach (ISectionDefinition section in new ISectionDefinition[] { new RectangleSectionGeometry(Mm(50), Mm(50)), new CircleSectionGeometry(Mm(50)) })
        {
            var block = Assert.Single(View(section).Blocks);
            Assert.Equal("y and z", Assert.Single(block.Headers).PlainText);
            Assert.All(block.Rows, row => Assert.Single(row.Cells));
        }
    }

    [Fact]
    public void AsymmetricTeeShowsBothModulusRowsAndRepeatsEqualValuesOfTheOtherAxis()
    {
        using var culture = new UiCultureScope("en-US");
        var block = Assert.Single(View(new TSectionGeometry(Mm(60), Mm(60), Mm(7), Mm(7), Mm(0))).Blocks);
        Assert.Equal(["y", "z"], block.Headers.Select(h => h.PlainText));
        Assert.Equal(3, block.Rows.Count); // I, W+, W-
        var plus = block.Rows[1].Cells; var minus = block.Rows[2].Cells;
        Assert.NotEqual(plus[0], minus[0]);
        Assert.Equal(plus[1], minus[1]); // z is symmetric: repeated
    }

    [Fact]
    public void AngleAlwaysShowsReferenceAndPrincipalBlocksWithProductAndAngle()
    {
        using var culture = new UiCultureScope("en-US");
        var view = View(new AngleSectionGeometry(Mm(60), Mm(40), Mm(6), Mm(0)));
        Assert.Equal(2, view.Blocks.Count);
        var reference = view.Blocks[0]; var principal = view.Blocks[1];
        Assert.Equal(["y", "z"], reference.Headers.Select(h => h.PlainText));
        Assert.Equal(4, reference.Rows.Count); // I, Iyz, W+, W-
        Assert.True(reference.Rows[1].Spans);
        Assert.Contains("Product", reference.Rows[1].Label.PlainText);
        Assert.Equal(["u", "v"], principal.Headers.Select(h => h.PlainText));
        var angle = principal.Rows[^1];
        Assert.True(angle.Spans);
        Assert.EndsWith("°", Assert.Single(angle.Cells));
    }

    [Fact]
    public void EqualLegAngleMergesTheReferenceBlockButNotThePrincipalBlock()
    {
        using var culture = new UiCultureScope("en-US");
        var view = View(new AngleSectionGeometry(Mm(50), Mm(50), Mm(5), Mm(0)));
        Assert.Equal("y and z", Assert.Single(view.Blocks[0].Headers).PlainText);
        Assert.Equal(["u", "v"], view.Blocks[1].Headers.Select(h => h.PlainText));
        // The product of inertia is not an axis value and does not prevent the merge.
        Assert.NotEqual(0, SectionPropertyModel.Of(new AngleSectionGeometry(Mm(50), Mm(50), Mm(5), Mm(0))).Reference!.ProductInertia);
    }

    [Fact]
    public void OtherParametricShapesNeverShowThePrincipalBlockOrProduct()
    {
        using var culture = new UiCultureScope("en-US");
        foreach (ISectionDefinition section in new ISectionDefinition[]
                 { new RectangleSectionGeometry(Mm(70), Mm(100)), new ISectionGeometry(Mm(100), Mm(100), Mm(12), Mm(10), Mm(5)),
                   new USectionGeometry(Mm(100), Mm(50), Mm(6), Mm(8), Mm(0)) })
        {
            var view = View(section);
            var block = Assert.Single(view.Blocks);
            Assert.DoesNotContain(block.Rows, row => row.Spans);
        }
    }

    // A 60 mm wide parallelogram whose upper side is displaced by the skew, as a drawing with coordinate residue stores it.
    private static ContourSectionDefinition Skewed(double height, double skew)
    {
        var points = new[] { (0d, 0d), (60, 0), (60 + skew, height), (skew, height) }
            .Select(p => SectionPoint.FromMeters(p.Item1 / 1000, p.Item2 / 1000)).ToArray();
        return new(new SectionGeometry(new SectionContour(points.Select((p, i) => new SectionLine(p, points[(i + 1) % 4])))));
    }

    [Theory]
    [InlineData(60, 1)]
    [InlineData(40, 2)]
    public void AContourWithNeglectedResidueShowsTheValuesBendingUses(double height, int columns)
    {
        using var culture = new UiCultureScope("en-US");
        var section = Skewed(height, 1e-8);
        Assert.NotEqual(0, section.GeometryProperties.Iyz.MetersToTheFourth);
        var block = Assert.Single(View(section).Blocks);
        Assert.Equal(columns == 1 ? ["y and z"] : new[] { "y", "z" }, block.Headers.Select(h => h.PlainText));
        // Neither a product moment nor a principal axis angle.
        Assert.DoesNotContain(block.Rows, row => row.Spans);
        var model = SectionPropertyModel.Of(section);
        Assert.Null(model.Principal);
        var tensor = Core.Beams.InstalledSectionTensor.For(section, Core.Beams.SectionInstallation.Zero).Projection;
        Assert.Equal(tensor.Iy.MetersToTheFourth, model.ListAxes.Y!.Inertia);
        Assert.Equal(tensor.Iz.MetersToTheFourth, model.ListAxes.Z!.Inertia);
        Assert.Null(SectionPreviewGeometryResolver.FromSection(section).PrincipalAngle);
    }

    [Fact]
    public void ACoupledContourShowsBothAxisPairs()
    {
        using var culture = new UiCultureScope("en-US");
        var section = Skewed(60, 1e-3);
        var view = View(section);
        Assert.Equal(2, view.Blocks.Count);
        Assert.Contains(view.Blocks[0].Rows, row => row.Spans && row.Label.PlainText.Contains("Product"));
        Assert.EndsWith("°", Assert.Single(view.Blocks[1].Rows[^1].Cells));
        Assert.Equal(section.GeometryProperties.PrincipalAxisAngleRadians, SectionPreviewGeometryResolver.FromSection(section).PrincipalAngle);
    }

    [Fact]
    public void ValuesEqualWhenRoundedButNotUnroundedStayInTwoColumns()
    {
        using var culture = new UiCultureScope("en-US");
        // Differ by 1e-6 relative: identical in the display, outside the 1e-9 summary tolerance.
        var section = Manual(Axis(SectionAxisDesignation.Y, 1e-6, 1e-5), Axis(SectionAxisDesignation.Z, 1e-6 * (1 + 1e-6), 1e-5));
        var block = Assert.Single(View(section).Blocks);
        Assert.Equal(2, block.Headers.Count);
        Assert.Equal(block.Rows[0].Cells[0].TrimStart('≈', ' '), block.Rows[0].Cells[1].TrimStart('≈', ' ')); // looks equal …
        var equal = Manual(Axis(SectionAxisDesignation.Y, 1e-6, 1e-5), Axis(SectionAxisDesignation.Z, 1e-6 * (1 + 1e-12), 1e-5));
        Assert.Single(Assert.Single(View(equal).Blocks).Headers); // … but 1e-12 merges
    }

    [Fact]
    public void CustomSectionsShowOnlyTheirActualAxes()
    {
        using var culture = new UiCultureScope("en-US");
        var onlyZ = View(Manual(Axis(SectionAxisDesignation.Z, 2e-6, 2e-5)));
        Assert.Equal("z", Assert.Single(Assert.Single(onlyZ.Blocks).Headers).PlainText);
        var uv = View(Manual(Axis(SectionAxisDesignation.U, 3e-6, 3e-5), Axis(SectionAxisDesignation.V, 1e-6, 1e-5)));
        var principal = Assert.Single(uv.Blocks);
        Assert.Null(principal.Caption);
        Assert.Equal(["u", "v"], principal.Headers.Select(h => h.PlainText));
        Assert.DoesNotContain(principal.Rows, row => row.Spans);
    }

    [Fact]
    public void ListAndPickerAxesFollowTheSharedModel()
    {
        var angle = SectionPropertyModel.Of(new AngleSectionGeometry(Mm(60), Mm(40), Mm(6), Mm(0)));
        Assert.Equal(SectionAxisDesignation.Y, angle.PickerAxis!.Axis);
        Assert.Equal(SectionAxisDesignation.Y, angle.ListAxes.Y!.Axis);
        var uv = SectionPropertyModel.Of(Manual(Axis(SectionAxisDesignation.U, 3e-6, 3e-5), Axis(SectionAxisDesignation.V, 1e-6, 1e-5)));
        Assert.Null(uv.ListAxes.Y); Assert.Null(uv.ListAxes.Z); // never reinterpreted as y/z
        Assert.Equal(SectionAxisDesignation.U, uv.PickerAxis!.Axis);
        var zv = SectionPropertyModel.Of(Manual(Axis(SectionAxisDesignation.Z, 1e-6, 1e-5)));
        Assert.Equal(SectionAxisDesignation.Z, zv.PickerAxis!.Axis);
    }

    [Fact]
    public void ModelIsComputedOncePerDefinition()
    {
        var section = new RectangleSectionGeometry(Mm(70), Mm(100));
        Assert.Same(SectionPropertyModel.Of(section), SectionPropertyModel.Of(section));
    }

    [Fact]
    public void RectangleMatchesIndependentClosedFormInSi()
    {
        var axes = SectionPropertyModel.Of(new RectangleSectionGeometry(Mm(70), Mm(100))).Reference!;
        Assert.Equal(70e-3 * Math.Pow(100e-3, 3) / 12, axes.Find(SectionAxisDesignation.Y)!.Inertia, 15);
        Assert.Equal(70e-3 * Math.Pow(100e-3, 2) / 6, axes.Find(SectionAxisDesignation.Y)!.ModulusMin, 12);
        Assert.Equal(100e-3 * Math.Pow(70e-3, 3) / 12, axes.Find(SectionAxisDesignation.Z)!.Inertia, 15);
    }
}
