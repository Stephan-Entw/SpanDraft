using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpanDraft.Desktop.Persistence;

/// <summary>
/// The current project format. It keeps the V8 structure and bending representation and adds an optional plain-text
/// <c>note</c> to every user-defined entity. The historical V5 entity types stay unchanged, because several historical
/// formats share them.
/// </summary>
public sealed record ProjectFileV9
{
    public required string Format { get; init; }
    public required int FormatVersion { get; init; }
    public ProjectInfoV5? Info { get; init; }
    public required DocumentV9 Document { get; init; }
    public required PresentationV2 Presentation { get; init; }
}

/// <summary>The V8 document with note-bearing entity types; see <see cref="DocumentV8"/> for the shared fields.</summary>
public sealed record DocumentV9
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extensions { get; init; }

    public required double Length { get; init; }
    public Guid? SegmentId { get; init; }
    public string? BendingAxis { get; init; }
    public InstallationV8? Installation { get; init; }
    public string? SectionDisplayName { get; init; }
    public required MaterialV2 Material { get; init; }
    public required SectionV2 Section { get; init; }
    public required SupportV9[] Supports { get; init; }
    public required PointLoadV9[] PointLoads { get; init; }
    public required DistributedLoadV9[] DistributedLoads { get; init; }
    public required NamingV5 NamingState { get; init; }
    public SelfWeightV2? SelfWeight { get; init; }
    public SegmentV8[]? FurtherSegments { get; init; }
    public MomentReleaseV9[]? MomentReleases { get; init; }
}

/// <summary>A <see cref="SupportV5"/> with an optional note.</summary>
public sealed record SupportV9
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Type { get; init; }
    public double? Position { get; init; }
    public PositionRefV5? PositionRef { get; init; }
    public double? TranslationalStiffness { get; init; }
    public double? RotationalStiffness { get; init; }
    public bool? RigidTranslation { get; init; }
    public string? Note { get; init; }
}

/// <summary>A <see cref="PointLoadV5"/> with an optional note.</summary>
public sealed record PointLoadV9
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Type { get; init; }
    public double? Position { get; init; }
    public PositionRefV5? PositionRef { get; init; }
    public required double Value { get; init; }
    public string? Note { get; init; }
}

/// <summary>A <see cref="DistributedLoadV5"/> with an optional note.</summary>
public sealed record DistributedLoadV9
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public double? StartPosition { get; init; }
    public PositionRefV5? StartPositionRef { get; init; }
    public double? EndPosition { get; init; }
    public PositionRefV5? EndPositionRef { get; init; }
    public required double StartIntensity { get; init; }
    public required double EndIntensity { get; init; }
    public string? Note { get; init; }
}

/// <summary>A <see cref="MomentReleaseV5"/> with an optional note.</summary>
public sealed record MomentReleaseV9
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public double? Position { get; init; }
    public PositionRefV5? PositionRef { get; init; }
    public string? Note { get; init; }
}
