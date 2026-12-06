using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// Immutable snapshot of an installed beam in SI units: its length, its installed sections in their principal
/// representation and its supports, releases and loads. Every value is a stored Binary64 value; the snapshot is formed
/// upstream in gradual mode and every later decision reads its bits (DEV-96 plan, section 4.4).
/// </summary>
internal sealed class InstalledMechanicalInput
{
    internal InstalledMechanicalInput(double length, IEnumerable<InstalledSection> sections, MechanicalPrimitives primitives)
    {
        Length = length;
        Sections = sections.ToImmutableArray();
        Primitives = primitives;
    }

    internal double Length { get; }
    internal ImmutableArray<InstalledSection> Sections { get; }
    internal MechanicalPrimitives Primitives { get; }

    /// <summary>The spans of the sections, for the station model.</summary>
    internal ImmutableArray<SectionSpan> Spans => Sections.Select(section => new SectionSpan(section.Start, section.End))
        .ToImmutableArray();

    internal StationModel Stations() => StationModel.Create(Length, Spans, Primitives);
}
