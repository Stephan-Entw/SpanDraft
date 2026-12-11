using Avalonia;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The name cell of a model-panel row. Its tooltip names the entity in full when the cell clips it, and shows the
/// entity's optional note below the name; without either there is no tooltip. The tooltip content is rebuilt only
/// when the identifier, the note or the clipping changes, never on an ordinary layout pass.
/// </summary>
public sealed class OverviewEntityName : TechnicalTextBlock
{
    public static readonly StyledProperty<string?> NoteProperty =
        AvaloniaProperty.Register<OverviewEntityName, string?>(nameof(Note));

    public static readonly DirectProperty<OverviewEntityName, string?> NameToolTipProperty =
        AvaloniaProperty.RegisterDirect<OverviewEntityName, string?>(nameof(NameToolTip), name => name.NameToolTip);

    public static readonly DirectProperty<OverviewEntityName, EntityToolTipContent?> ToolTipContentProperty =
        AvaloniaProperty.RegisterDirect<OverviewEntityName, EntityToolTipContent?>(nameof(ToolTipContent), name => name.ToolTipContent);

    private string? _nameToolTip;
    private EntityToolTipContent? _toolTipContent;
    private bool _clipped;

    /// <summary>The note of the entity, or null.</summary>
    public string? Note { get => GetValue(NoteProperty); set => SetValue(NoteProperty, value); }

    /// <summary>The tooltip as plain text: the full identifier, then the note; null without a tooltip.</summary>
    public string? NameToolTip => _nameToolTip;

    /// <summary>The tooltip content of the row, or null without a tooltip.</summary>
    public EntityToolTipContent? ToolTipContent => _toolTipContent;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NoteProperty || change.Property == TextProperty) UpdateToolTip();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        _clipped = TextLayout.TextLines.Any(line => line.HasCollapsed);
        UpdateToolTip();
        return size;
    }

    private void UpdateToolTip()
    {
        string identifier = Text ?? "";
        bool shown = Note is not null || _clipped;
        SetAndRaise(NameToolTipProperty, ref _nameToolTip, !shown ? null : Note is { } note ? identifier + "\n" + note : identifier);
        if (!shown) SetAndRaise(ToolTipContentProperty, ref _toolTipContent, null);
        else if (_toolTipContent?.Shows(identifier, Note) != true)
            SetAndRaise(ToolTipContentProperty, ref _toolTipContent, new EntityToolTipContent(identifier, Note));
    }
}
