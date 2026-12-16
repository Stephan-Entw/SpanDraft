using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

/// <summary>Independent rounded-angle reference values (area strips and rectangle/quarter-disk integrals,
/// plus eigenvectors and convex-hull support distances). Values below use mm, mm², mm³, mm⁴ and radians.
/// No expected mechanical value is produced by SpanDraft. See the accompanying reference_angle.py.</summary>
public sealed class RoundedAngleAcceptanceTests
{
    private sealed record Reference(double B, double H, double T, double R,
        double A, double Cy, double Cz, double Iy, double Iz, double Iyz,
        double Wyp, double Wym, double Wzp, double Wzm,
        double Iu, double Iv, double Alpha, double Wup, double Wum, double Wvp, double Wvm);

    private static readonly Reference[] Cases =
    [
        new(60, 40, 6, 6,
            571.72566611769186085, 20.05980957841313007, 10.194938479834559411,
            72890.70750624849206, 204813.92845773152338, -70036.276515077649767,
            2445.5815149696055254, 7149.695670103871183, 5128.0158230551077396, 10210.163145224318937,
            235060.49894727938891, 42644.137016700626535, 1.1631211026643153981,
            7775.0147055506335667, 5774.1734859714870297, 1957.2296290789444409, 2463.1781033477135552),
        new(40, 60, 6, 6,
            571.72566611769186085, 10.194938479834559411, 20.05980957841313007,
            204813.92845773152338, 72890.70750624849206, -70036.276515077649767,
            5128.0158230551077396, 10210.163145224318937, 2445.5815149696055254, 7149.695670103871183,
            235060.49894727938891, 42644.137016700626535, 0.40767522413058122113,
            5774.1734859714870297, 7775.0147055506335667, 1957.2296290789444409, 2463.1781033477135552),
        new(60, 60, 6, 6,
            691.72566611769186085, 17.100287834917112406, 17.100287834917112406,
            234039.71551347165418, 234039.71551347165418, -137387.81548158757257,
            5455.507827485197773, 13686.302696939725452, 5455.507827485197773, 13686.302696939725452,
            371427.53099505922675, 96651.900031884081611, 0.78539816339744830962,
            8754.6308628660981044, 8754.6308628660981044, 4298.3931543865932321, 3996.61190424873293),
        new(60, 40, 6, 34,
            812.07972311254975408, 18.205752264283873218, 11.260621337503760495,
            84845.594501747977206, 221215.24738766572306, -80090.68315463344425,
            2952.2417828910179591, 7534.716953776587547, 5292.9591839171140721, 12150.843545292373973,
            258214.48858440363754, 47846.353305010062731, 1.138035443500982958,
            9034.7733986425270308, 6052.3146628827258078, 2281.5374917639872801, 2679.3233376225425458),
    ];

    private static Length Mm(double value) => Length.FromMillimeters(value);
    private static AngleSectionGeometry Shape(Reference r) => new(Mm(r.B), Mm(r.H), Mm(r.T), Mm(r.R));
    private static double I(double mm4) => mm4 * 1e-12;
    private static double W(double mm3) => mm3 * 1e-9;

    private static void CheckAxis(AxisValues? actual, SectionAxisDesignation designation, double i, double wp, double wm)
    {
        Assert.NotNull(actual);
        Assert.Equal(designation, actual.Axis);
        Close(I(i), actual.Inertia);
        Close(W(wp), actual.ModulusPositive);
        Close(W(wm), actual.ModulusNegative);
        Close(W(Math.Min(wp, wm)), actual.ModulusMin);
    }

    [Theory]
    [InlineData(0)] // unequal legs
    [InlineData(1)] // interchanged legs; different signed principal support distances
    [InlineData(2)] // equal legs
    [InlineData(3)] // maximum permissible inner radius
    public void RoundedAngleMatchesIndependentPropertiesAndDrawingData(int index)
    {
        var r = Cases[index];
        var section = Shape(r);
        var p = section.GeometryProperties;
        Close(r.A * 1e-6, section.Area.SquareMeters);
        Close(r.Cy * 1e-3, p.Centroid.Y.Meters);
        Close(r.Cz * 1e-3, p.Centroid.Z.Meters);
        Close(I(r.Iy), p.Iy.MetersToTheFourth);
        Close(I(r.Iz), p.Iz.MetersToTheFourth);
        Close(I(r.Iyz), p.Iyz.MetersToTheFourth);
        Close(I(r.Iu), p.I1.MetersToTheFourth);
        Close(I(r.Iv), p.I2.MetersToTheFourth);
        Close(r.Alpha, p.PrincipalAxisAngleRadians, 1);
        Close(W(r.Wup), p.W1Positive.CubicMeters);
        Close(W(r.Wum), p.W1Negative.CubicMeters);
        Close(W(r.Wvp), p.W2Positive.CubicMeters);
        Close(W(r.Wvm), p.W2Negative.CubicMeters);

        // The extra reference axes are display-only; the mechanical axes remain u/v.
        Assert.Equal(new[] { SectionAxisDesignation.U, SectionAxisDesignation.V }, section.Axes.Select(a => a.AxisDesignation).ToArray());
        var a = section.ReferenceAxes;
        Close(I(r.Iy), a.Iy.MetersToTheFourth);
        Close(I(r.Iz), a.Iz.MetersToTheFourth);
        Close(I(r.Iyz), a.Iyz.MetersToTheFourth);
        Close(W(r.Wyp), a.WyPositive.CubicMeters);
        Close(W(r.Wym), a.WyNegative.CubicMeters);
        Close(W(r.Wzp), a.WzPositive.CubicMeters);
        Close(W(r.Wzm), a.WzNegative.CubicMeters);

        // Verify the exact values crossing the UI-model boundary, not just mutual agreement.
        var model = SectionPropertyModel.Of(section);
        Assert.False(model.IsGiven);
        Assert.True(model.IsAngle);
        Close(r.A * 1e-6, model.Area);
        CheckAxis(model.Reference!.Find(SectionAxisDesignation.Y), SectionAxisDesignation.Y, r.Iy, r.Wyp, r.Wym);
        CheckAxis(model.Reference.Find(SectionAxisDesignation.Z), SectionAxisDesignation.Z, r.Iz, r.Wzp, r.Wzm);
        Close(I(r.Iyz), model.Reference.ProductInertia!.Value);
        CheckAxis(model.Principal!.Find(SectionAxisDesignation.U), SectionAxisDesignation.U, r.Iu, r.Wup, r.Wum);
        CheckAxis(model.Principal.Find(SectionAxisDesignation.V), SectionAxisDesignation.V, r.Iv, r.Wvp, r.Wvm);
        Close(r.Alpha, model.Principal.AngleRadians!.Value, 1);

        // The drawing must use the same physical centroid, axes and fillet, not a surrogate profile.
        var preview = SectionPreviewGeometryResolver.FromSection(SectionEditorType.Angle,
            SectionDefinitionViewModel.PresetValues(section), section);
        Close(r.B * 1e-3, preview.Width);
        Close(r.H * 1e-3, preview.Height);
        Close(r.Cy * 1e-3, preview.Centroid!.Value.X);
        Close(r.Cz * 1e-3, preview.Centroid!.Value.Y);
        Close(r.Alpha, preview.PrincipalAngle!.Value, 1);
        Assert.Equal(new[] { "b", "h", "r", "t" }, preview.Dimensions.Keys.Order().ToArray());
        Close(r.R * 1e-3, preview.Dimensions["r"].Value);
        var arc = Assert.Single(Assert.Single(preview.Contours), s => s.Center is not null);
        double tangent = (r.T + r.R) * 1e-3;
        Close(tangent, arc.Center!.Value.X);
        Close(tangent, arc.Center!.Value.Y);
        Close(tangent, arc.Start.X);
        Close(r.T * 1e-3, arc.Start.Y);
        Close(r.T * 1e-3, arc.End.X);
        Close(tangent, arc.End.Y);
        Close(-Math.PI / 2, arc.Sweep, 1);
    }

    [Theory]
    [InlineData("de-DE", UnitProfileKind.MechanicalEngineering)]
    [InlineData("en-US", UnitProfileKind.MechanicalEngineering)]
    [InlineData("de-DE", UnitProfileKind.StructuralEngineering)]
    [InlineData("en-US", UnitProfileKind.StructuralEngineering)]
    [InlineData("de-DE", UnitProfileKind.UnitedStates)]
    [InlineData("en-US", UnitProfileKind.UnitedStates)]
    public void RoundedAngleListTableAndPickerUseTheIndependentReferenceValues(string language, UnitProfileKind kind)
    {
        using var culture = new UiCultureScope(language);
        var r = Cases[0];
        var section = Shape(r);
        var profile = kind switch
        {
            UnitProfileKind.MechanicalEngineering => UnitProfile.MechanicalEngineering,
            UnitProfileKind.StructuralEngineering => UnitProfile.StructuralEngineering,
            UnitProfileKind.UnitedStates => UnitProfile.UnitedStates,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var options = new ResultPresentationOptions(profile, significantDigits: 5);
        // Formatting is deliberately shared; the expected SI quantities are independent.
        string N(double value, QuantityKind quantity) => QuantityFormatter.FormatResultNumber(value, quantity, options);
        string IN(double value) => N(I(value), QuantityKind.SecondMomentOfArea);
        string WN(double value) => N(W(value), QuantityKind.SectionModulus);
        string iu = profile[QuantityKind.SecondMomentOfArea].Symbol;
        string wu = profile[QuantityKind.SectionModulus].Symbol;

        var library = new UserSectionLibrary([new SectionLibraryEntry("Acceptance L", section)]);
        var result = SectionLibraryListBuilder.Build(library, [],
            new SectionListQuery("", null, SectionListColumn.Name, false, new HashSet<string> { "shape:Angle" }), options);
        var row = Assert.Single(result.Rows, candidate => !candidate.IsHeader);
        Assert.Equal(IN(r.Iy), row.Iy);
        Assert.Equal(IN(r.Iz), row.Iz);
        Assert.Equal(WN(Math.Min(r.Wyp, r.Wym)), row.Wy);
        Assert.Equal(WN(Math.Min(r.Wzp, r.Wzm)), row.Wz);
        Assert.Equal($"Iy  {IN(r.Iy)} {iu}\nWy  {WN(Math.Min(r.Wyp, r.Wym))} {wu}",
            SectionDisplay.PickerValues(section, options));

        // Both the detail pane and the editor call this presenter.
        var view = SectionPropertyPresenter.Present(SectionPropertyModel.Of(section), options);
        Assert.Equal(N(r.A * 1e-6, QuantityKind.Area), view.Area);
        Assert.Equal(profile[QuantityKind.Area].Symbol, view.AreaUnit);
        Assert.Equal(2, view.Blocks.Count);
        var reference = view.Blocks[0];
        var principal = view.Blocks[1];
        Assert.Equal(new[] { "y", "z" }, reference.Headers.Select(h => h.PlainText).ToArray());
        Assert.Equal(new[] { "u", "v" }, principal.Headers.Select(h => h.PlainText).ToArray());
        Assert.Equal(4, reference.Rows.Count);
        Assert.Equal(4, principal.Rows.Count);
        void Row(PropertyBlockView block, int index, string unit, bool spans, params string[] expected)
        {
            var actual = block.Rows[index];
            Assert.Equal(unit, actual.Unit);
            Assert.Equal(spans, actual.Spans);
            Assert.Equal(expected, actual.Cells.ToArray());
        }
        Row(reference, 0, iu, false, IN(r.Iy), IN(r.Iz));
        Row(reference, 1, iu, true, IN(r.Iyz));
        Row(reference, 2, wu, false, WN(r.Wyp), WN(r.Wzp));
        Row(reference, 3, wu, false, WN(r.Wym), WN(r.Wzm));
        Row(principal, 0, iu, false, IN(r.Iu), IN(r.Iv));
        Row(principal, 1, wu, false, WN(r.Wup), WN(r.Wvp));
        Row(principal, 2, wu, false, WN(r.Wum), WN(r.Wvm));
        Row(principal, 3, "", true, language == "de-DE" ? "66,6°" : "66.6°");
    }
}
