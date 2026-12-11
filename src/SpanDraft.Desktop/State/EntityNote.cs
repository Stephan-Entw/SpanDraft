namespace SpanDraft.Desktop.State;

/// <summary>
/// The optional plain-text note of a user-defined entity. Null, empty and whitespace-only text is the absent note;
/// any other text is kept unchanged except that CRLF and CR line endings become LF.
/// </summary>
public static class EntityNote
{
    public static string? Normalize(string? note) =>
        string.IsNullOrWhiteSpace(note) ? null : note.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>
    /// Appends <paramref name="paragraph"/> to <paramref name="note"/> as a separate paragraph; an absent note becomes
    /// the paragraph alone.
    /// </summary>
    public static string Append(string? note, string paragraph)
    {
        ArgumentException.ThrowIfNullOrEmpty(paragraph);
        string? existing = Normalize(note);
        return existing is null ? paragraph : existing.TrimEnd('\n') + "\n\n" + paragraph;
    }
}
