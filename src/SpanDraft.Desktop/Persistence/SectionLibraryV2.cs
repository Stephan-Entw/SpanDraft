namespace SpanDraft.Desktop.Persistence;

// Independent wire contract of library versions 2 and 3: V1 plus own groups and favorites. Version 3 can also contain
// contours and is otherwise the same. The section DTOs are shared with V1; they
// carry only the original geometry and manual values, never derived properties.
internal sealed record SectionLibraryV2
{
    public required string Format { get; init; }
    public required int FormatVersion { get; init; }
    public required SectionLibraryGroupV2[] Groups { get; init; }
    public required SectionLibraryEntryV2[] Entries { get; init; }
}

internal sealed record SectionLibraryGroupV2
{
    public required string Name { get; init; }
}

/// <summary>An entry without its section, which the codec reads on its own.</summary>
internal sealed record SectionLibraryEntryHeadV2
{
    public required string Name { get; init; }
    public string? Group { get; init; }
    public bool Favorite { get; init; }
    public bool IsAutomaticName { get; init; }
}

internal sealed record SectionLibraryEntryV2
{
    public required string Name { get; init; }
    public required LibrarySectionV1 Section { get; init; }
    /// <summary>Absent or null: the entry belongs to the group of its shape.</summary>
    public string? Group { get; init; }
    /// <summary>Absent: false. An explicit null or a non-boolean value is invalid.</summary>
    public bool Favorite { get; init; }
    /// <summary>Absent: false (the user chose the name). An explicit null or a non-boolean value is invalid.</summary>
    public bool IsAutomaticName { get; init; }
}

/// <summary>Part of the format from version 3; the codec refuses it in earlier versions.</summary>
internal sealed record ContourSectionLibraryV3 : LibrarySectionV1
{
    public override string Type => "contour";
    public required ContourGeometryWire Geometry { get; init; }
}
