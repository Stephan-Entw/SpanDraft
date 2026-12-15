namespace SpanDraft.Desktop.Libraries;

/// <summary>Where a section is placed. This is the only source of a group assignment in a service operation.</summary>
public abstract record SectionGroupTarget
{
    private SectionGroupTarget() { }

    /// <summary>The group derived from the section's shape.</summary>
    public sealed record ByShape : SectionGroupTarget;

    /// <summary>An existing own group, as the caller saw it. A stale instance is a conflict.</summary>
    public sealed record Existing(SectionLibraryGroup Group) : SectionGroupTarget;

    /// <summary>A group created in the same transaction as the assignment.</summary>
    public sealed record New(string Name) : SectionGroupTarget;

    public static SectionGroupTarget Shape { get; } = new ByShape();
}

public enum SectionGroupMove { Earlier, Later }
