namespace SpanDraft.Core.Beams;

/// <summary>
/// The mechanical contract of a beam (docs/DOMAIN.md#segment-bending). It is authoritative and
/// immutable; it is never inferred from a solve or from a single segment.
/// </summary>
public enum BeamMechanics
{
    /// <summary>The historical scalar bending in one common plane about the selected section axes.</summary>
    LegacyPlanar,

    /// <summary>
    /// Global x/y/z bending. A segment is either an installed geometric section or a manual section idealized as
    /// decoupled about its selected tabulated axis.
    /// </summary>
    GlobalBending
}
