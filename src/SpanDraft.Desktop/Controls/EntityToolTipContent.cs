using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The passive hover content of an entity tooltip, shared by the model panel and the drawing: the identifier on the
/// first line and the optional note below it, at most <see cref="MaxContentWidth"/> wide, wrapping between and inside
/// words and keeping its paragraphs. Only <see cref="MaxNoteLines"/> rendered lines of a note are shown, the last one
/// ending in an ellipsis when more follows; the full note stays in the entity and its flyout.
/// </summary>
public sealed class EntityToolTipContent : StackPanel
{
    public const double MaxContentWidth = 300;
    public const int MaxNoteLines = 12;

    public EntityToolTipContent(string identifier, string? note)
    {
        Identifier = identifier;
        Note = note;
        MaxWidth = MaxContentWidth;
        Spacing = 2;
        IsHitTestVisible = false;
        Children.Add(IdentifierBlock = Block(identifier));
        IdentifierBlock.FontWeight = FontWeight.Medium;
        if (note is not null)
        {
            NoteBlock = new NotePreview { Text = note, TextWrapping = TextWrapping.Wrap };
            NoteBlock[!TextBlock.FontSizeProperty] = new DynamicResourceExtension("SecondarySize");
            Children.Add(NoteBlock);
        }
    }

    public string Identifier { get; }
    public string? Note { get; }
    internal TextBlock IdentifierBlock { get; }
    internal NotePreview? NoteBlock { get; }

    /// <summary>True when the content shows this identifier and note, so a caller can keep it instead of rebuilding.</summary>
    public bool Shows(string identifier, string? note) => Identifier == identifier && Note == note;

    private static TextBlock Block(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block[!TextBlock.FontSizeProperty] = new DynamicResourceExtension("SecondarySize");
        return block;
    }

    /// <summary>
    /// The note as shown: complete up to <see cref="MaxNoteLines"/> rendered lines at the current width; a longer note
    /// is cut at the end of the last shown line, which ends in an explicit ellipsis. Its text stays the full note.
    /// </summary>
    internal sealed class NotePreview : TextBlock
    {
        /// <summary>The text as laid out; differs from <see cref="TextBlock.Text"/> only when the note is cut.</summary>
        internal string? ShownText { get; private set; }

        protected override TextLayout CreateTextLayout(string? text)
        {
            ShownText = text;
            if (text is null) return base.CreateTextLayout(text);
            var size = GetMaxSizeFromConstraint();
            var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
            // Count the rendered lines without a height limit, which would drop lines without an ellipsis.
            using var full = new TextLayout(text, typeface, FontSize, Foreground, TextAlignment, TextWrapping,
                maxWidth: size.Width, lineHeight: LineHeight);
            if (full.TextLines.Count <= MaxNoteLines) return base.CreateTextLayout(text);
            var last = full.TextLines[MaxNoteLines - 1];
            string kept = text[..Math.Min(text.Length, last.FirstTextSourceIndex + last.Length)].TrimEnd();
            while (true)
            {
                string shown = kept + "\u2026";
                var cut = new TextLayout(shown, typeface, FontSize, Foreground, TextAlignment, TextWrapping,
                    maxWidth: size.Width, lineHeight: LineHeight);
                if (cut.TextLines.Count <= MaxNoteLines || kept.Length == 0)
                {
                    ShownText = shown;
                    return cut;
                }
                kept = kept[..^1].TrimEnd();
            }
        }
    }
}
