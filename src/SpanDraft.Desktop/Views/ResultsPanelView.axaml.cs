using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>The results panel: calculated values for display only; nothing in it opens an editor.</summary>
public partial class ResultsPanelView : UserControl
{
    private ProjectOverviewState? _overview;
    private Dictionary<Cell, string?> _values = new();
    private readonly record struct Cell(string? Table, object? Row, string? Name, int Column);

    public ResultsPanelView()
    {
        InitializeComponent();
        if (!PanelMotion.Enabled) return;
        LayoutUpdated += (_, _) => RefreshHighlights();
        DataContextChanged += (_, _) => ResetHighlights();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !IsVisible) ResetHighlights();
        };
    }

    private void ResetHighlights()
    {
        _overview = null;
        _values.Clear();
    }

    // Overview is immutable. Compare rendered strings once after a new projection has
    // populated its templates. Rounding, labels and recycled containers must not flash.
    internal void RefreshHighlights()
    {
        if (!IsEffectivelyVisible || DataContext is not EditorViewModel editor ||
            ReferenceEquals(_overview, editor.Overview)) return;
        _overview = editor.Overview;
        if (!_overview.Analysis.IsSuccess)
        {
            _values.Clear();
            return;
        }

        var changed = new List<TechnicalTextBlock>();
        var next = new Dictionary<Cell, string?>();
        foreach (var text in ResultsScroll.GetVisualDescendants().OfType<TechnicalTextBlock>())
        {
            if (!text.IsEffectivelyVisible) continue;
            object? row = text.DataContext switch
            {
                ProjectOverviewReaction reaction => (object?)reaction.Id ?? reaction.Name,
                ProjectOverviewReleaseResult release => release.Id,
                ProjectOverviewSegmentAssessment assessment => assessment.Heading,
                _ => null
            };
            var key = new Cell(text.FindAncestorOfType<ItemsControl>()?.Name, row, text.Name, OverviewTableRow.GetColumn(text));
            if (_values.TryGetValue(key, out var previous) && previous != text.Text) changed.Add(text);
            next[key] = text.Text;
        }
        _values = next;
        if (changed.Count == 0 || !this.TryFindResource("Accent", out var resource) || resource is not ISolidColorBrush accent) return;

        var tint = new SolidColorBrush(accent.Color);
        foreach (var text in changed) text.Background = tint;
        EditorMotion.Run(this, EditorMotion.Highlight, progress =>
        {
            tint.Opacity = .18 * (1 - progress * progress * (3 - 2 * progress));
            if (progress < 1) return;
            foreach (var text in changed)
                if (ReferenceEquals(text.Background, tint)) text.ClearValue(TextBlock.BackgroundProperty);
        });
    }
}
