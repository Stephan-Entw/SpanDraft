namespace SpanDraft.Desktop.Persistence;

// Independent V2 library wire contract: V1 plus own groups and favorites. The section DTOs are shared with V1; they
// carry only the original geometry parameters and manual values, never derived properties.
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
