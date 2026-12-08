namespace SpanDraft.Desktop.Persistence;

// Current envelope. V7 adds the mechanical contract of the beam; every other field keeps its V6 contract, so a segment
// still states exactly one of bendingAxis and installationAngleRadians. Which of them the contract allows for which
// section, and which sections may share a beam, is decided by Core and never stored.
public sealed record ProjectFileV7
{
    public required string Format { get; init; }
    public required int FormatVersion { get; init; }
    public ProjectInfoV5? Info { get; init; }
    public required DocumentV7 Document { get; init; }
    public required PresentationV2 Presentation { get; init; }
}

public sealed record DocumentV7 : DocumentV6
{
    /// <summary><c>legacyPlanar</c> or <c>globalBending</c>.</summary>
    public required string Mechanics { get; init; }
}
