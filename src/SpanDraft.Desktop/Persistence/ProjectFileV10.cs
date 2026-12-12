namespace SpanDraft.Desktop.Persistence;

public sealed record ProjectFileV10
{
    public required string Format { get; init; }
    public required int FormatVersion { get; init; }
    public ProjectInfoV10? Info { get; init; }
    public required DocumentV9 Document { get; init; }
    public required PresentationV2 Presentation { get; init; }
}

public sealed record ProjectInfoV10
{
    public string? CalculationTitle { get; init; }
    public string? ProjectTitle { get; init; }
    public string? Reference { get; init; }
    public string? Author { get; init; }
}
