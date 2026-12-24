using System.Runtime.CompilerServices;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Sections;

/// <summary>Unrounded SI values of one bending axis.</summary>
public sealed record AxisValues(SectionAxisDesignation Axis, double Inertia, double ModulusPositive, double ModulusNegative)
{
    /// <summary>The smaller of W⁺ and W⁻.</summary>
    public double ModulusMin => Math.Min(ModulusPositive, ModulusNegative);
    public string Letter => Axis.ToString().ToLowerInvariant();
}

/// <summary>One group of axes (reference y/z or principal u/v) with its block-specific values.</summary>
public sealed record AxisBlock(IReadOnlyList<AxisValues> Axes, double? ProductInertia = null, double? AngleRadians = null)
{
    public AxisValues? Find(SectionAxisDesignation axis) => Axes.FirstOrDefault(a => a.Axis == axis);
}

/// <summary>
/// The one display basis for section properties: list, detail pane, editor preview and picker all read these numbers.
/// Values stay in SI and unrounded; <see cref="SectionPropertyPresenter"/> formats them. Nothing here is persisted or
/// takes part in definition equality, selection or solving.
/// </summary>
public sealed class SectionPropertyModel
{
    private static readonly ConditionalWeakTable<ISectionDefinition, SectionPropertyModel> Cache = [];

    private SectionPropertyModel(double area, bool isGiven, AxisBlock? reference, AxisBlock? principal)
    {
        Area = area; IsGiven = isGiven; Reference = reference; Principal = principal;
    }

    /// <summary>Square metres.</summary>
    public double Area { get; }
    /// <summary>Custom sections show given values; geometric sections show results.</summary>
    public bool IsGiven { get; }
    /// <summary>Axes y and z (the drawn orientation). Absent for custom u/v sections.</summary>
    public AxisBlock? Reference { get; }
    /// <summary>Axes u and v. Present for angles, coupled contours and custom u/v sections.</summary>
    public AxisBlock? Principal { get; }
    public bool IsAngle => Principal?.AngleRadians is not null;

    /// <summary>Computed once per immutable definition; unit, sort and presentation changes never recompute it.</summary>
    public static SectionPropertyModel Of(ISectionDefinition section) => Cache.GetValue(section, Create);

    private static SectionPropertyModel Create(ISectionDefinition source)
    {
        var section = SectionDefinitionCompatibility.Normalize(source);
        static AxisValues Values(SectionAxisProperties a) => new(a.AxisDesignation, a.SecondMomentOfArea.MetersToTheFourth,
            a.PositiveSectionModulus.CubicMeters, a.NegativeSectionModulus.CubicMeters);
        if (section is AngleSectionGeometry angle)
        {
            var r = angle.ReferenceAxes;
            var reference = new AxisBlock([
                new(SectionAxisDesignation.Y, r.Iy.MetersToTheFourth, r.WyPositive.CubicMeters, r.WyNegative.CubicMeters),
                new(SectionAxisDesignation.Z, r.Iz.MetersToTheFourth, r.WzPositive.CubicMeters, r.WzNegative.CubicMeters)],
                ProductInertia: r.Iyz.MetersToTheFourth);
            var principal = new AxisBlock(angle.Axes.Select(Values).ToArray(), AngleRadians: angle.GeometryProperties.PrincipalAxisAngleRadians);
            return new(angle.Area.SquareMeters, false, reference, principal);
        }
        // A contour offering y and z is bent about them like any other decoupled shape and shows the values of these axes.
        if (section is ContourSectionDefinition contour && contour.Axes[0].AxisDesignation == SectionAxisDesignation.U)
        {
            var p = GeometryIntegration.Calculate(contour.Geometry, out var moduli);
            return new(p.Area.SquareMeters, false,
                new([new(SectionAxisDesignation.Y, p.Iy.MetersToTheFourth, moduli.WyPositive.CubicMeters, moduli.WyNegative.CubicMeters),
                    new(SectionAxisDesignation.Z, p.Iz.MetersToTheFourth, moduli.WzPositive.CubicMeters, moduli.WzNegative.CubicMeters)],
                    ProductInertia: p.Iyz.MetersToTheFourth),
                new([new(SectionAxisDesignation.U, p.I1.MetersToTheFourth, p.W1Positive.CubicMeters, p.W1Negative.CubicMeters),
                    new(SectionAxisDesignation.V, p.I2.MetersToTheFourth, p.W2Positive.CubicMeters, p.W2Negative.CubicMeters)],
                    AngleRadians: p.PrincipalAxisAngleRadians));
        }
        AxisBlock? Block(params SectionAxisDesignation[] designations)
        {
            var axes = section.Axes.Where(a => designations.Contains(a.AxisDesignation)).Select(Values).ToArray();
            return axes.Length == 0 ? null : new(axes);
        }
        return new(section.Area.SquareMeters, section is ManualSectionDefinition,
            Block(SectionAxisDesignation.Y, SectionAxisDesignation.Z), Block(SectionAxisDesignation.U, SectionAxisDesignation.V));
    }

    /// <summary>The y/z columns of the list. u/v-only sections leave all four values empty; nothing is reinterpreted.</summary>
    public (AxisValues? Y, AxisValues? Z) ListAxes => (Reference?.Find(SectionAxisDesignation.Y), Reference?.Find(SectionAxisDesignation.Z));

    /// <summary>The axis the section picker shows: y, otherwise the first existing of z, u, v.</summary>
    public AxisValues? PickerAxis => new[] { SectionAxisDesignation.Y, SectionAxisDesignation.Z, SectionAxisDesignation.U, SectionAxisDesignation.V }
        .Select(a => Reference?.Find(a) ?? Principal?.Find(a)).FirstOrDefault(a => a is not null);

    /// <summary>Visual-summary tolerance only (relative 1e-9); never used for identity, selection or solving.</summary>
    internal static bool SameForDisplay(double a, double b) => SectionDefinitionViewModel.NearlyEqual(a, b);
}
