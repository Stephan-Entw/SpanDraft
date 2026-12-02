namespace SpanDraft.Desktop.Persistence;

internal sealed record SectionLibraryFile
{
    public required string Format { get; init; }
    public required int FormatVersion { get; init; }
    public required SectionLibraryEntryWire[] Entries { get; init; }
}

internal sealed record SectionLibraryEntryWire
{
    public required string Name { get; init; }
    public required SectionV2 Section { get; init; }
}
