using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;

namespace SpanDraft.Desktop.State;

/// <summary>
/// One beam segment: its length, section, material and bending definition. The beam is the ordered chain of its
/// segments, so a segment's extent follows from the lengths in front of it. A segment keeps its identity across
/// edits; <see cref="Id"/> is what positions refer to, never the segment's order. The display name is desktop
/// metadata of the section and never carries over to another segment.
/// </summary>
public sealed record EditorSegment
{
    /// <summary>A segment with planar bending about the explicitly selected section axis.</summary>
    public EditorSegment(Material material, ISectionDefinition section, SectionAxisDesignation bendingAxis,
        string? sectionDisplayName = null)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(section);
        if (!Enum.IsDefined(bendingAxis))
            throw new ArgumentOutOfRangeException(nameof(bendingAxis), bendingAxis, "Unknown bending axis.");
        ValidateAxis(section, bendingAxis, nameof(bendingAxis));
        ValidateDisplayName(sectionDisplayName);
        Material = material;
        Section = section;
        Bending = new SegmentBending.PlanarAxis(bendingAxis);
        SectionDisplayName = sectionDisplayName;
    }

    /// <summary>A segment with an explicit planar or installed bending definition.</summary>
    public EditorSegment(Material material, ISectionDefinition section, SegmentBending bending,
        string? sectionDisplayName = null)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(bending);
        switch (bending)
        {
            case SegmentBending.PlanarAxis planar:
                ValidateAxis(section, planar.Axis, nameof(bending));
                break;
            case SegmentBending.InstalledGeometry when section is not IGeometricSectionDefinition:
                throw new ArgumentException("Installed geometry requires a geometric section definition.", nameof(bending));
            case SegmentBending.InstalledGeometry:
                break;
            default:
                throw new ArgumentException("Unknown bending definition.", nameof(bending));
        }
        ValidateDisplayName(sectionDisplayName);
        Material = material;
        Section = section;
        Bending = bending;
        SectionDisplayName = sectionDisplayName;
    }

    /// <summary>
    /// The stable identity. <see cref="Guid.Empty"/> means "not assigned yet"; a document assigns it when it takes
    /// the segment, and operations that create a segment give it a new one.
    /// </summary>
    public Guid Id { get; init; }

    /// <summary>The extent along the beam axis; zero until a document or a caller assigns it.</summary>
    public Length Length { get; init; }

    public Material Material { get; }
    public ISectionDefinition Section { get; }
    public SegmentBending Bending { get; }
    public BendingMode Mode => Bending.Mode;

    /// <summary>The selected planar axis; installed geometry has none and never gets a substitute.</summary>
    public SectionAxisDesignation BendingAxis => Bending is SegmentBending.PlanarAxis planar ? planar.Axis :
        throw new InvalidOperationException("An installed-geometry segment has no planar bending axis.");

    /// <summary>Null selects a generated name; explicit names are desktop metadata.</summary>
    public string? SectionDisplayName { get; }

    /// <summary>The same segment (identity and length) with another section and planar axis; the material is kept.</summary>
    public EditorSegment WithSection(ISectionDefinition section, SectionAxisDesignation bendingAxis, string? sectionDisplayName) =>
        new EditorSegment(Material, section, bendingAxis, sectionDisplayName) { Id = Id, Length = Length };

    /// <summary>The same segment (identity and length) with another section and bending; the material is kept.</summary>
    public EditorSegment WithSection(ISectionDefinition section, SegmentBending bending, string? sectionDisplayName) =>
        new EditorSegment(Material, section, bending, sectionDisplayName) { Id = Id, Length = Length };

    /// <summary>The same segment (identity, length, section and name) with another bending definition.</summary>
    public EditorSegment WithBending(SegmentBending bending) => WithSection(Section, bending, SectionDisplayName);

    /// <summary>The same segment (identity and length) with another material.</summary>
    public EditorSegment WithMaterial(Material material) =>
        new EditorSegment(material, Section, Bending, SectionDisplayName) { Id = Id, Length = Length };

    private static void ValidateAxis(ISectionDefinition section, SectionAxisDesignation bendingAxis, string parameterName)
    {
        SectionAxisProperties axis;
        try { axis = section.GetAxis(bendingAxis); }
        catch (KeyNotFoundException e)
        { throw new ArgumentException("The section does not provide the selected bending axis.", parameterName, e); }
        if (axis is null || axis.AxisDesignation != bendingAxis)
            throw new ArgumentException("The section did not resolve the selected bending axis.", parameterName);
    }

    private static void ValidateDisplayName(string? sectionDisplayName)
    {
        if (sectionDisplayName is not null && (string.IsNullOrWhiteSpace(sectionDisplayName) || sectionDisplayName != sectionDisplayName.Trim()))
            throw new ArgumentException("Section display names must be nonempty and trimmed.", nameof(sectionDisplayName));
    }
}
