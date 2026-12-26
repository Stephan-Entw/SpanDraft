using SpanDraft.Core.Sections;

namespace SpanDraft.Desktop.Sections;

/// <summary>What the CAD import hands over: the finished section, and the file name only as the proposed name of the profile.</summary>
/// <param name="Name">Null if the file name gives no name.</param>
public sealed record ImportedSection(ContourSectionDefinition Section, string? Name);
