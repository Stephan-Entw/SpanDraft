namespace SpanDraft.Desktop.State;

/// <summary>Validated project information, independent of file names and user preferences.</summary>
public sealed record ProjectInfo
{
    public ProjectInfo(string? calculationTitle, string? projectTitle, string? reference, string? author)
    {
        CalculationTitle = Optional(calculationTitle);
        ProjectTitle = Optional(projectTitle);
        Reference = Optional(reference);
        Author = Optional(author);
    }

    public string? CalculationTitle { get; }
    public string? ProjectTitle { get; }
    public string? Reference { get; }
    public string? Author { get; }

    internal static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    public static ProjectInfo? Normalize(ProjectInfo? value) =>
        value is { CalculationTitle: null, ProjectTitle: null, Reference: null, Author: null } ? null : value;

    internal static ProjectInfo Historical(string title, string? project, string? reference, string? author) =>
        new(Optional(title) ?? throw new ArgumentException("Missing calculation title."), project, reference, author);
}
