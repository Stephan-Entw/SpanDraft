using SpanDraft.Core.Sections;

namespace SpanDraft.Core.Beams;

/// <summary>
/// The mechanical bending state of one segment: either planar bending about one selected section axis or the
/// complete geometric section installed about global x. A segment never carries both.
/// </summary>
public abstract record SegmentBending
{
    private SegmentBending()
    {
    }

    public abstract BendingMode Mode { get; }

    /// <summary>
    /// Bending about an explicitly selected section axis. In the historical planar contract it is valid for every
    /// section definition; in global bending it is the tabulated principal axis of a manual section only.
    /// </summary>
    public sealed record PlanarAxis : SegmentBending
    {
        public PlanarAxis(SectionAxisDesignation axis)
        {
            if (!Enum.IsDefined(axis))
                throw new ArgumentOutOfRangeException(nameof(axis), axis, "Unknown bending axis.");
            Axis = axis;
        }

        public SectionAxisDesignation Axis { get; }
        public override BendingMode Mode => BendingMode.PlanarAxis;
    }

    /// <summary>
    /// The complete section geometry installed about global x by a rotation; valid only for a section implementing
    /// <see cref="IGeometricSectionDefinition"/>. The stored section geometry is never rotated.
    /// </summary>
    public sealed record InstalledGeometry(SectionInstallation Installation) : SegmentBending
    {
        public override BendingMode Mode => BendingMode.InstalledGeometry;
    }
}
