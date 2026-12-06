using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;

namespace SpanDraft.Core.Beams;

/// <summary>
/// A beam stretch between two exact positions with constant material, section and bending definition. Planar
/// bending resolves the selected section axis once at construction; installed geometry resolves its global section
/// tensor once. Whether consecutive segments tile the beam is checked by BeamModelValidator.
/// </summary>
public sealed class BeamSegment
{
    private readonly SectionAxisProperties? _axisProperties;
    private readonly InstalledSectionTensor? _installedTensor;

    /// <summary>Creates a segment with planar bending about the explicitly selected section axis.</summary>
    public BeamSegment(Length start, Length end, Material material, ISectionDefinition section,
        SectionAxisDesignation bendingAxis)
    {
        ValidateCommon(start, end, material, section);
        if (!Enum.IsDefined(bendingAxis))
            throw new ArgumentOutOfRangeException(nameof(bendingAxis), bendingAxis, "Unknown bending axis.");
        _axisProperties = ResolveAxis(section, bendingAxis, nameof(bendingAxis));
        Start = start;
        End = end;
        Material = material;
        Section = section;
        Bending = new SegmentBending.PlanarAxis(bendingAxis);
    }

    /// <summary>Creates a segment with an explicit planar or installed bending definition.</summary>
    public BeamSegment(Length start, Length end, Material material, ISectionDefinition section, SegmentBending bending)
    {
        ValidateCommon(start, end, material, section);
        ArgumentNullException.ThrowIfNull(bending);
        switch (bending)
        {
            case SegmentBending.PlanarAxis planar:
                _axisProperties = ResolveAxis(section, planar.Axis, nameof(bending));
                break;
            case SegmentBending.InstalledGeometry installed:
                if (section is not IGeometricSectionDefinition geometric)
                    throw new ArgumentException("Installed geometry requires a geometric section definition.",
                        nameof(bending));
                _installedTensor = InstalledSectionTensor.For(geometric, installed.Installation);
                break;
            default:
                throw new ArgumentException("Unknown bending definition.", nameof(bending));
        }

        Start = start;
        End = end;
        Material = material;
        Section = section;
        Bending = bending;
    }

    public Length Start { get; }
    public Length End { get; }
    public Material Material { get; }
    public ISectionDefinition Section { get; }
    public SegmentBending Bending { get; }
    public BendingMode Mode => Bending.Mode;

    /// <summary>The selected planar axis; only defined for <see cref="BendingMode.PlanarAxis"/>.</summary>
    public SectionAxisDesignation BendingAxis => Bending is SegmentBending.PlanarAxis planar ? planar.Axis :
        throw new InvalidOperationException("An installed-geometry segment has no planar bending axis.");

    /// <summary>The resolved planar axis properties; only defined for <see cref="BendingMode.PlanarAxis"/>.</summary>
    public SectionAxisProperties BendingAxisProperties => _axisProperties ??
        throw new InvalidOperationException("An installed-geometry segment has no planar bending axis.");

    /// <summary>The installed global section tensor; only defined for <see cref="BendingMode.InstalledGeometry"/>.</summary>
    /// <remarks>
    /// Resolution is total for every valid geometric section and installation, so an installed segment never fails
    /// to construct for numerical reasons. Numerical limits of the analysis are analysis errors, never read failures.
    /// </remarks>
    public InstalledSectionTensor InstalledTensor => _installedTensor ??
        throw new InvalidOperationException("A planar segment has no installed section tensor.");

    private static void ValidateCommon(Length start, Length end, Material material, ISectionDefinition section)
    {
        if (start.Meters >= end.Meters)
            throw new ArgumentOutOfRangeException(nameof(end), "End position must be greater than start position.");
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(section);
    }

    private static SectionAxisProperties ResolveAxis(ISectionDefinition section, SectionAxisDesignation axis,
        string parameterName)
    {
        SectionAxisProperties axisProperties;
        try
        {
            axisProperties = section.GetAxis(axis);
        }
        catch (KeyNotFoundException exception)
        {
            throw new ArgumentException($"The section does not provide bending axis {axis}.", parameterName, exception);
        }
        if (axisProperties is null || axisProperties.AxisDesignation != axis)
            throw new ArgumentException("The section did not resolve the selected bending axis.", parameterName);
        return axisProperties;
    }
}
