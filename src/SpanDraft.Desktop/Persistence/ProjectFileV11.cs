namespace SpanDraft.Desktop.Persistence;

/// <summary>The V10 structure, in which a section can also be a contour. Earlier versions never contain one.</summary>
public sealed record ProjectFileV11
{
    public required string Format { get; init; }
    public required int FormatVersion { get; init; }
    public ProjectInfoV10? Info { get; init; }
    public required DocumentV9 Document { get; init; }
    public required PresentationV2 Presentation { get; init; }
}

/// <summary>Part of the format from V11 and of setup recovery from version 6; the codec refuses it in earlier versions.</summary>
public sealed record ContourSectionV11 : SectionV2
{
    public override string Type => "contour";
    public required ContourGeometryWire Geometry { get; init; }
}
