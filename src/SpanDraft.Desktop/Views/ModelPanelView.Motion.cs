using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

public partial class ModelPanelView
{
    private EditorViewModel? _observed;
    private readonly record struct Row(ItemsControl Table, Guid Id, int Index);
    private Dictionary<Row, double>? _previous;
    private Dictionary<ModelGroup, double>? _groups;

    internal void ObserveEditor()
    {
        StopObserving();
        _observed = DataContext as EditorViewModel;
        if (_observed is not null) _observed.PropertyChanged += DocumentChanged;
    }

    private void StopObserving()
    {
        if (_observed is not null) _observed.PropertyChanged -= DocumentChanged;
        _observed = null;
        LayoutUpdated -= AnimateRows;
        _previous = null;
        _groups = null;
    }

    private IEnumerable<ItemsControl> Tables =>
        [SupportTable, MomentReleaseTable, ForceTable, MomentTable, DistributedLoadTable, SelfWeightTable, SegmentTable];

    private Row Key(ItemsControl table, object? item, int index) =>
        new(table, item is ProjectOverviewItem entity ? entity.Id : Guid.Empty,
            table == SelfWeightTable || table == SegmentTable ? index : 0);

    private IEnumerable<(Row Key, Control Control)> Rows()
    {
        foreach (var table in Tables)
        {
            if (!table.IsEffectivelyVisible) continue;
            for (int i = 0; i < table.ItemCount; i++)
                if (table.ContainerFromIndex(i) is { } container)
                    yield return (Key(table, table.Items[i], i), container);
        }
    }

    private IEnumerable<ModelGroup> Groups =>
        [BeamGroup, SupportsGroup, MomentReleaseGroup, PointLoadGroup, DistributedLoadGroup, SelfWeightGroup];

    // Document is notified before Overview replaces the item containers. Capture only
    // structural changes, never a drag, rename or recalculation of existing entities.
    private void DocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EditorViewModel.Document) || !IsEffectivelyVisible || _observed is null) return;
        var next = _observed.Overview;
        var upcoming = new HashSet<Row>();
        void Include(ItemsControl table, System.Collections.IEnumerable items)
        {
            int i = 0;
            foreach (var item in items) upcoming.Add(Key(table, item, i++));
        }
        Include(SupportTable, next.Supports);
        Include(MomentReleaseTable, next.MomentReleases);
        Include(ForceTable, next.Forces);
        Include(MomentTable, next.Moments);
        Include(DistributedLoadTable, next.UserDistributedLoads);
        Include(SelfWeightTable, next.SelfWeights);
        Include(SegmentTable, next.Segments);
        if (Tables.Sum(t => t.ItemCount) == upcoming.Count &&
            Tables.All(t => t.Items.Cast<object>().Select((item, i) => Key(t, item, i)).All(upcoming.Contains))) return;

        _previous = new();
        _groups = new();
        foreach (var group in Groups)
            if (group.IsEffectivelyVisible) _groups[group] = group.Bounds.Y;
        foreach (var (key, control) in Rows())
        {
            _previous[key] = control.Bounds.Y;
            if (!upcoming.Contains(key) && control.TranslatePoint(default, ModelScroll) is { } p &&
                p.Y >= 0 && p.Y + control.Bounds.Height <= ModelScroll.Bounds.Height)
                EditorMotion.FadeCopy(control, EditorMotion.Exit);
        }
        LayoutUpdated -= AnimateRows;
        LayoutUpdated += AnimateRows;
    }

    private void AnimateRows(object? sender, EventArgs e)
    {
        LayoutUpdated -= AnimateRows;
        if (_previous is not { } previous || _groups is not { } groups) return;
        _previous = null;
        _groups = null;
        if (!IsEffectivelyVisible) return;
        var moving = new List<(Control Target, TranslateTransform Move, double Offset, bool Added)>();
        void Add(Control control, bool existed, double oldY)
        {
            var offset = existed ? oldY - control.Bounds.Y : -5;
            if (existed && Math.Abs(offset) < .5) return;
            // A second edit can interrupt the first group's entrance.
            if (existed) control.Opacity = 1;
            var move = new TranslateTransform();
            control.RenderTransform = move;
            moving.Add((control, move, offset, !existed));
        }
        foreach (var group in Groups)
            if (group.IsEffectivelyVisible) Add(group, groups.TryGetValue(group, out var y), y);
        foreach (var (key, control) in Rows())
            Add(control, previous.TryGetValue(key, out var y), y);
        if (moving.Count == 0) return;
        EditorMotion.Run(this, EditorMotion.Row, progress =>
        {
            var remaining = EditorMotion.Remaining(progress);
            foreach (var (target, move, offset, added) in moving)
            {
                if (target.RenderTransform != move) continue;
                move.Y = offset * remaining;
                if (added) target.Opacity = 1 - remaining;
                if (progress == 1) target.ClearValue(RenderTransformProperty);
            }
        });
    }
}
