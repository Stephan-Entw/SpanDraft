using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The immutable mechanical snapshot of a global bending beam in SI units, as far as both of its forms share it: length,
/// section spans and the original supports, releases and loads. It is either an <see cref="InstalledMechanicalInput"/>
/// (geometric sections only) or a <see cref="ManualCompatibleInput"/> (at least one manual section).
/// </summary>
internal abstract class RegularInput
{
    private protected RegularInput(double length, MechanicalPrimitives primitives)
    {
        Length = length;
        Primitives = primitives;
    }

    internal double Length { get; }
    internal MechanicalPrimitives Primitives { get; }

    /// <summary>The spans of the sections, for the station model.</summary>
    internal abstract ImmutableArray<SectionSpan> Spans { get; }

    internal StationModel Stations() => StationModel.Create(Length, Spans, Primitives);
}

/// <summary>
/// Immutable snapshot of an installed beam in SI units: its length, its installed sections in their principal
/// representation and its supports, releases and loads. Every value is a stored Binary64 value; the snapshot is formed
/// upstream in gradual mode and every later decision reads its bits (DEV-96 plan, section 4.4).
/// </summary>
internal sealed class InstalledMechanicalInput : RegularInput
{
    internal InstalledMechanicalInput(double length, IEnumerable<InstalledSection> sections, MechanicalPrimitives primitives)
        : base(length, primitives) => Sections = sections.ToImmutableArray();

    internal ImmutableArray<InstalledSection> Sections { get; }

    internal override ImmutableArray<SectionSpan> Spans => Sections
        .Select(section => new SectionSpan(section.Start, section.End)).ToImmutableArray();
}
