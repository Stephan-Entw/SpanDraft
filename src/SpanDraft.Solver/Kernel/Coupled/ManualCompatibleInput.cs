using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// One section of a beam with at least one manual section (docs/AUTOMATIC_BENDING_COMPATIBILITY.md, section 4). Only its
/// vertical bending stiffness is a number; there is no stored or computed lateral stiffness. Every value is a stored
/// Binary64 value.
/// </summary>
internal abstract record CompatibleSection
{
    internal abstract double Start { get; }
    internal abstract double End { get; }
    internal abstract double E { get; }

    /// <summary>The second moment of area of the vertical bending.</summary>
    internal abstract double VerticalSecondMoment { get; }
}

/// <summary>A geometric section whose installed tensor is decoupled; a coupled one has no vertical second moment.</summary>
internal sealed record DecoupledGeometrySection(InstalledSection Geometry) : CompatibleSection
{
    internal override double Start => Geometry.Start;
    internal override double End => Geometry.End;
    internal override double E => Geometry.E;
    internal override double VerticalSecondMoment => InstalledClassification.VerticalSecondMoment(Geometry);
}

/// <summary>
/// A manual section about its selected tabulated axis, with the directed moduli of the positive and negative transverse
/// side.
/// </summary>
internal sealed record ManualSection(double SectionStart, double SectionEnd, double YoungsModulus,
    double SecondMomentOfArea, double PositiveSectionModulus, double NegativeSectionModulus) : CompatibleSection
{
    internal override double Start => SectionStart;
    internal override double End => SectionEnd;
    internal override double E => YoungsModulus;
    internal override double VerticalSecondMoment => SecondMomentOfArea;
}

/// <summary>The immutable snapshot of a global bending beam with at least one manual section.</summary>
internal sealed class ManualCompatibleInput : RegularInput
{
    internal ManualCompatibleInput(double length, IEnumerable<CompatibleSection> sections, MechanicalPrimitives primitives)
        : base(length, primitives) => Sections = sections.ToImmutableArray();

    internal ImmutableArray<CompatibleSection> Sections { get; }

    internal override ImmutableArray<SectionSpan> Spans => Sections
        .Select(section => new SectionSpan(section.Start, section.End)).ToImmutableArray();
}
