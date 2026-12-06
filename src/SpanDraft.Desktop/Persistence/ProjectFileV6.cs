namespace SpanDraft.Desktop.Persistence;

// Current envelope. V6 adds the installed-geometry bending representation; everything else keeps its V5 contract.
// Every segment states exactly one bending representation: bendingAxis (planar) or installationAngleRadians
// (installed geometry). V5 readers ignore unknown fields, so an installation could not be added to V5 safely.
public sealed record ProjectFileV6
{
    public required string Format { get; init; }
    public required int FormatVersion { get; init; }
    public ProjectInfoV5? Info { get; init; }
    public required DocumentV6 Document { get; init; }
    public required PresentationV2 Presentation { get; init; }
}

public sealed record DocumentV6
{
    /// <summary>
    /// The length (m) of the first segment, which for a one-segment project is the beam length. The beam length of
    /// several segments is the sum of the segment lengths and is not stored a second time.
    /// </summary>
    public required double Length { get; init; }

    /// <summary>The identity of the first segment.</summary>
    public Guid? SegmentId { get; init; }

    /// <summary>Planar bending of the first segment about this axis; exactly one bending representation is present.</summary>
    public string? BendingAxis { get; init; }

    /// <summary>
    /// The installation of the first segment's geometric section about x, in canonical radians (-pi, pi]; exactly
    /// one bending representation is present.
    /// </summary>
    public double? InstallationAngleRadians { get; init; }

    public string? SectionDisplayName { get; init; }
    public required MaterialV2 Material { get; init; }
    public required SectionV2 Section { get; init; }
    public required SupportV5[] Supports { get; init; }
    public required PointLoadV5[] PointLoads { get; init; }
    public required DistributedLoadV5[] DistributedLoads { get; init; }
    public required NamingV5 NamingState { get; init; }
    public SelfWeightV2? SelfWeight { get; init; }

    /// <summary>
    /// The segments after the first, in order; absent for a beam of one segment. The first segment is described by
    /// the document's <c>material</c>, <c>section</c>, bending representation, <c>sectionDisplayName</c> and
    /// <c>length</c>. All segments share one bending mode.
    /// </summary>
    public SegmentV6[]? FurtherSegments { get; init; }

    /// <summary>The internal moment releases (hinges); absent for a beam without any.</summary>
    public MomentReleaseV5[]? MomentReleases { get; init; }
}

/// <summary>A beam segment after the first, with its <c>length</c> (m), <c>id</c> and one bending representation.</summary>
public sealed record SegmentV6
{
    public Guid? Id { get; init; }
    public required double Length { get; init; }
    public required MaterialV2 Material { get; init; }
    public required SectionV2 Section { get; init; }
    public string? BendingAxis { get; init; }
    public double? InstallationAngleRadians { get; init; }
    public string? SectionDisplayName { get; init; }
}
