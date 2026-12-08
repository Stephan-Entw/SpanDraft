using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;

namespace SpanDraft.Desktop.State;

/// <summary>Only confirmed Create values; no session, input buffers or navigation state.</summary>
public sealed record ProjectSetupDraft(Length? Length = null, Material? Material = null,
    ISectionDefinition? Section = null, SegmentBending? Bending = null,
    string? SectionDisplayName = null, string? CalculationTitle = null, string? ProjectTitle = null,
    string? Reference = null, string? Author = null, IReadOnlyList<SetupSegmentDraft>? FurtherSegments = null,
    BeamMechanics? Mechanics = null)
{
    internal static SegmentBending DefaultBending { get; } = new SegmentBending.PlanarAxis(SectionAxisDesignation.Y);
    /// <summary>The description a segment of a global-bending draft has before a section is confirmed.</summary>
    private static SegmentBending EmptyGlobalBending { get; } = new SegmentBending.InstalledGeometry(SectionInstallation.Zero);

    /// <summary>The placeholder of a segment without a confirmed section; it names no section of its own.</summary>
    internal static SegmentBending EmptyBending(BeamMechanics mechanics) =>
        mechanics == BeamMechanics.GlobalBending ? EmptyGlobalBending : DefaultBending;

    /// <summary>The explicit contract, or the one a historical draft names by its first segment.</summary>
    internal BeamMechanics EffectiveMechanics => Mechanics
        ?? (Bending is SegmentBending.InstalledGeometry ? BeamMechanics.GlobalBending : BeamMechanics.LegacyPlanar);
    internal SegmentBending EffectiveBending => Bending ?? EmptyBending(EffectiveMechanics);
    public bool ContentEquals(ProjectSetupDraft other) => EffectiveMechanics == other.EffectiveMechanics && Length == other.Length
        && (FurtherSegments ?? []).Count == (other.FurtherSegments ?? []).Count
        && (FurtherSegments ?? []).Zip(other.FurtherSegments ?? []).All(pair => pair.First.ContentEquals(pair.Second))
        && CalculationTitle == other.CalculationTitle && ProjectTitle == other.ProjectTitle
        && Reference == other.Reference && Author == other.Author
        && EffectiveBending == other.EffectiveBending && SectionDisplayName == other.SectionDisplayName
        && (ReferenceEquals(Material, other.Material) || Material is { } a && other.Material is { } b
            && ProjectState.MaterialContentEquals(a, b))
        && (ReferenceEquals(Section, other.Section) || Section is { } x && other.Section is { } y
            && ProjectState.SectionContentEquals(x, y));
}

/// <summary>A segment after the first in a new project that is still being set up; everything may be missing.</summary>
public sealed record SetupSegmentDraft(Length? Length, Material? Material, ISectionDefinition? Section,
    SegmentBending Bending, string? SectionDisplayName)
{
    public bool ContentEquals(SetupSegmentDraft other) => Length == other.Length
        && Equals(Bending, other.Bending) && SectionDisplayName == other.SectionDisplayName
        && (ReferenceEquals(Material, other.Material) || Material is { } a && other.Material is { } b
            && ProjectState.MaterialContentEquals(a, b))
        && (ReferenceEquals(Section, other.Section) || Section is { } x && other.Section is { } y
            && ProjectState.SectionContentEquals(x, y));
}
