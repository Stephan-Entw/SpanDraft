using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections;

/// <summary>
/// Read-only display values about the coordinate (reference) axes y and z of a section whose solver axes are the
/// principal axes. They never take part in the section's axis list, the solver or its validity.
/// </summary>
public sealed record SectionReferenceAxes(
    SecondMomentOfArea Iy, SecondMomentOfArea Iz, ProductMomentOfArea Iyz,
    SectionModulus WyPositive, SectionModulus WyNegative,
    SectionModulus WzPositive, SectionModulus WzNegative);
