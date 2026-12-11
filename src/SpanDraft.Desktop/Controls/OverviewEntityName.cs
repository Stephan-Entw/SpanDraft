using Avalonia;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The name cell of a model-panel row. Its tooltip names the entity in full when the cell clips it, and shows the
/// entity's optional note below the name; without either there is no tooltip.
/// </summary>
public sealed class OverviewEntityName : TechnicalTextBlock
{
    public static readonly StyledProperty<string?> NoteProperty =
        AvaloniaProperty.Register<OverviewEntityName, string?>(nameof(Note));

    public static readonly DirectProperty<OverviewEntityName, string?> NameToolTipProperty =
        AvaloniaProperty.RegisterDirect<OverviewEntityName, string?>(nameof(NameToolTip), name => name.NameToolTip);

    private string? _nameToolTip;
    private bool _clipped;

    /// <summary>The note of the entity, or null.</summary>
    public string? Note { get => GetValue(NoteProperty); set => SetValue(NoteProperty, value); }

    public string? NameToolTip => _nameToolTip;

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

    private void UpdateToolTip() => SetAndRaise(NameToolTipProperty, ref _nameToolTip,
        Note is { } note ? Text + "\n" + note : _clipped ? Text : null);
}
