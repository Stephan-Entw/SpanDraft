using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.Views;

public partial class SectionLibraryView : UserControl
{
    private static readonly DataFormat<string> EntryFormat = DataFormat.CreateStringApplicationFormat("spandraft-section-entry");
    private SectionLibraryViewModel? _model;
    private PointerPressedEventArgs? _press;
    private SectionChoice? _dragged;
    private Control? _hinted;

    public SectionLibraryView()
    {
        InitializeComponent();
        Loaded += (_, _) => Search.Focus();
        DataContextChanged += (_, _) => Attach();
        KeyDown += ProjectKeyDown;
        ListCard.SizeChanged += (_, e) => { if (_model is not null) _model.ListWidth = e.NewSize.Width; };
        LayoutUpdated += (_, _) => FitDrawing();
        SectionEntries.AddHandler(PointerPressedEvent, RowPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        SectionEntries.AddHandler(PointerMovedEvent, RowPointerMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        SectionEntries.AddHandler(PointerReleasedEvent, (_, _) => _press = null, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        SectionEntries.AddHandler(DragDrop.DragOverEvent, RowDragOver);
        SectionEntries.AddHandler(DragDrop.DragLeaveEvent, (_, _) => ClearHint());
        SectionEntries.AddHandler(DragDrop.DropEvent, RowDrop);
        SectionEntries.SelectionChanged += (_, _) =>
        {
            // A group header is never a selection: put the highlight back on the selected entry row.
            if (_model is not null && !ReferenceEquals(SectionEntries.SelectedItem, _model.SelectedRow)) SectionEntries.SelectedItem = _model.SelectedRow;
        };
        KeyDown += (_, e) =>
        {
            if (e.Handled || DataContext is not SectionLibraryViewModel model) return;
            bool inText = e.Source is TextBox;
            if (e.Key == Key.Escape) { e.Handled = true; model.BackCommand.Execute(null); }
            else if (e.Key == Key.Enter && e.Source is ListBoxItem { DataContext: SectionListRow { IsHeader: false } })
            { e.Handled = true; Activate(model); }
            else if (e.Key == Key.Delete && !inText && !model.IsSelection && model.DeleteCommand.CanExecute(null))
            { e.Handled = true; model.DeleteCommand.Execute(null); }
        };
    }

    /// <summary>The drawing takes the height that header, values and storage leave free, so the pane does not scroll
    /// while there is room; below its minimum the pane scrolls instead of shrinking the technical drawing further.</summary>
    private void FitDrawing()
    {
        if (!Drawing.IsVisible || DetailScroll.Viewport.Height <= 0) return;
        double others = DetailBody.Bounds.Height - Drawing.Bounds.Height;
        if (Drawing.HeightAtFullWidth(Drawing.Bounds.Width) is not { } natural) return;
        // Never higher than the full width needs (values and storage follow directly), never below what the control can draw.
        double height = Math.Floor(Math.Max(182, Math.Min(natural, DetailScroll.Viewport.Height - others)));
        if (Math.Abs(Drawing.Height - height) >= 1) Drawing.Height = height;
    }

    private void Attach()
    {
        if (_model is not null) _model.PropertyChanged -= ModelChanged;
        _model = DataContext as SectionLibraryViewModel;
        if (_model is not null) _model.PropertyChanged += ModelChanged;
        BuildColumnHeader();
    }

    private void UpdateTwins()
    {
        if (_model is null) return;
        string? key = _model.SelectedRow?.EntryKey;
        foreach (var container in SectionEntries.GetRealizedContainers().OfType<ListBoxItem>())
            container.Classes.Set("twin", key is not null && container.DataContext is SectionListRow { IsHeader: false } row && row.EntryKey == key && !ReferenceEquals(row, _model.SelectedRow));
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SectionLibraryViewModel.SelectedRow) or nameof(SectionLibraryViewModel.Rows))
            Avalonia.Threading.Dispatcher.UIThread.Post(UpdateTwins, Avalonia.Threading.DispatcherPriority.Loaded);
        if (e.PropertyName is nameof(SectionLibraryViewModel.Presentation) or nameof(SectionLibraryViewModel.SortColumn) or nameof(SectionLibraryViewModel.SortDescending)
            or nameof(SectionLibraryViewModel.ShowValueColumns) or nameof(SectionLibraryViewModel.IsEditing)) BuildColumnHeader();
    }

    private static TechnicalText Label(SectionListColumn column, ResultPresentationOptions options)
    {
        var (symbol, kind) = column switch
        {
            SectionListColumn.Iy => (TechnicalSymbols.Inertia("y"), QuantityKind.SecondMomentOfArea),
            SectionListColumn.Iz => (TechnicalSymbols.Inertia("z"), QuantityKind.SecondMomentOfArea),
            SectionListColumn.Wy => (TechnicalSymbols.Modulus("y"), QuantityKind.SectionModulus),
            _ => (TechnicalSymbols.Modulus("z"), QuantityKind.SectionModulus)
        };
        return symbol + " (" + options.Profile[kind].Symbol + ")";
    }

    private void BuildColumnHeader()
    {
        ColumnHeader.Children.Clear();
        if (_model is null) return;
        ColumnHeader.IsEnabled = !_model.IsEditing;
        // Narrow list (below 720): name and favorite only.
        ColumnHeader.ColumnDefinitions = new ColumnDefinitions(_model.ShowValueColumns ? "*,84,84,84,84,28" : "*,28");
        var columns = _model.ShowValueColumns
            ? new[] { SectionListColumn.Name, SectionListColumn.Iy, SectionListColumn.Wy, SectionListColumn.Iz, SectionListColumn.Wz }
            : new[] { SectionListColumn.Name };
        for (int i = 0; i < columns.Length; i++)
        {
            var column = columns[i];
            var text = new TextBlock { FontWeight = column == SectionListColumn.Name ? Avalonia.Media.FontWeight.SemiBold : Avalonia.Media.FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
            if (column != SectionListColumn.Name) text.Foreground = Avalonia.Application.Current!.FindResource("TextSecondary") as Avalonia.Media.IBrush;
            if (column == SectionListColumn.Name) text.Text = Strings.MaterialDesignation;
            else TechnicalTextPresenter.SetContent(text, Label(column, _model.Presentation));
            var icon = new PathIcon { Width = 12, Height = 12, Margin = column == SectionListColumn.Name ? new Thickness(4, 0, 0, 0) : new Thickness(0, 0, 4, 0), Foreground = Avalonia.Application.Current!.FindResource(column == _model.SortColumn ? "TextPrimary" : "TextMuted") as Avalonia.Media.IBrush,
                Data = (Avalonia.Media.Geometry)Avalonia.Application.Current.FindResource(column != _model.SortColumn ? "OwnIcon.ChevronUpDown" : _model.SortDescending ? "OwnIcon.ChevronDown" : "OwnIcon.ChevronUp")! };
            var content = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = column == SectionListColumn.Name ? HorizontalAlignment.Left : HorizontalAlignment.Right };
            if (column == SectionListColumn.Name) content.Children.Add(text); else content.Children.Add(icon);
            content.Children.Add(column == SectionListColumn.Name ? icon : text);
            var button = new Button { Content = content, HorizontalContentAlignment = column == SectionListColumn.Name ? HorizontalAlignment.Left : HorizontalAlignment.Right };
            button.Classes.Add("sortHeader");
            if (column == SectionListColumn.Name) button.Margin = new Thickness(56, 0, 0, 0); // aligns with the names behind the shape icon
            Avalonia.Automation.AutomationProperties.SetName(button, string.Format(Strings.SortBy, text.Text ?? ""));
            if (column is SectionListColumn.Wy or SectionListColumn.Wz) ToolTip.SetTip(button, Strings.GroupColumnTooltipWMin);
            button.Click += (_, _) => _model?.SortBy(column);
            Grid.SetColumn(button, i);
            ColumnHeader.Children.Add(button);
        }
    }

    private void Activate(SectionLibraryViewModel model)
    {
        var command = model.IsSelection ? model.UseCommand : model.EditCommand;
        if (command.CanExecute(null)) command.Execute(null);
    }

    private async void SearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || DataContext is not SectionLibraryViewModel model) return;
        // Enter takes a hit, not the draft that is listed beside the hits.
        if (model.Rows.FirstOrDefault(r => !r.IsHeader && !r.IsDraft && !r.IsPinned) is not { } hit) return;
        e.Handled = true;
        model.SelectedRow = hit;
        await model.SelectionSwitch;
        // A refused change stays where it is; after an accepted one the row is looked up in the current list.
        if (DataContext != model || model.SelectedRow is not { } selected || selected.EntryKey != hit.EntryKey) return;
        SectionEntries.ScrollIntoView(selected);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            ((model.SelectedRow is { } current ? SectionEntries.ContainerFromItem(current) : null) ?? SectionEntries).Focus(NavigationMethod.Tab));
    }

    private void RowPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is not ListBoxItem item) return;
        bool header = (e.Container.DataContext as SectionListRow)?.IsHeader == true;
        item.Classes.Set("header", header);
        item.Focusable = !header;
        Avalonia.Threading.Dispatcher.UIThread.Post(UpdateTwins, Avalonia.Threading.DispatcherPriority.Loaded);
        item.ContextRequested -= RowContextRequested;
        item.ContextRequested += RowContextRequested;
    }

    private void RowContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: SectionListRow row } item || DataContext is not SectionLibraryViewModel model) return;
        var menu = model.IsEditing || row.IsDraft ? null : row.IsHeader ? (row.IsOwnGroup ? GroupMenu(model, row) : null) : EntryMenu(model, row);
        if (menu is null) return;
        e.Handled = true;
        menu.ShowAt(item);
    }

    private void EntriesDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not SectionLibraryViewModel model || e.Source is not Control source) return;
        if (source.FindAncestorOfType<Button>(true) is not null) return;
        var item = source as ListBoxItem ?? source.FindAncestorOfType<ListBoxItem>();
        if (item?.DataContext is not SectionListRow row) return;
        e.Handled = true;
        if (row.IsHeader) { if (row.Collapsible) model.ToggleBlock(row.BlockKey); return; }
        Activate(model);
    }

    private void ToggleBlockClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SectionListRow row } && DataContext is SectionLibraryViewModel model) model.ToggleBlock(row.BlockKey);
        e.Handled = true;
    }

    private async void RowStarClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not SectionLibraryViewModel model) return;
        if (sender is Control { DataContext: SectionListRow { IsDraft: true } }) { model.ToggleDetailFavorite(); return; }
        if (sender is Control { DataContext: SectionListRow { Choice: { } choice } }) await model.ToggleFavoriteAsync(choice);
    }

    private async void DetailStarClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is SectionLibraryViewModel { IsEditing: true } editing) { editing.ToggleDetailFavorite(); return; }
        if (DataContext is SectionLibraryViewModel { Selected: { } choice } model) await model.ToggleFavoriteAsync(choice);
    }

    // Escape leaves a project definition as the header's cancel button does; a name being typed is reverted first.
    private void ProjectKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Escape || DataContext is not SectionLibraryViewModel { IsProjectEdit: true, Editor: { } editor }) return;
        e.Handled = true;
        if (editor.IsEditingName) editor.CancelNameEdit(); else editor.CancelCommand.Execute(null);
    }

    private void CancelEditClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is SectionLibraryViewModel model) _ = model.TryLeaveEditAsync();
    }

    /// <summary>"Neuer Querschnitt": the eight parametric shapes, a separator and the custom section (E2).</summary>
    private void NewMenuClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Control anchor || DataContext is not SectionLibraryViewModel model || !model.CanStartNew) return;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        menu.Items.Add(new MenuItem { Header = Strings.ParametricShapeCaption, IsEnabled = false, FontWeight = Avalonia.Media.FontWeight.SemiBold });
        foreach (var form in model.NewMenuForms)
        {
            var item = new MenuItem { Header = form.Label, Icon = new SectionShapeIcon { Type = form.Value, Width = 18, Height = 18 } };
            var captured = form.Value;
            item.Click += (_, _) => model.StartNew(captured);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var custom = new MenuItem { Header = model.CustomFormLabel, Icon = new SectionShapeIcon { Type = SectionEditorType.Manual, Width = 18, Height = 18 } };
        custom.Click += (_, _) => model.StartNew(SectionEditorType.Manual);
        menu.Items.Add(custom);
        menu.ShowAt(anchor);
    }

    private void GroupMenuClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control control && control.DataContext is SectionListRow row && DataContext is SectionLibraryViewModel model && GroupMenu(model, row) is { } menu) menu.ShowAt(control);
    }

    private void DetailMenuClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control control && DataContext is SectionLibraryViewModel { SelectedRow: { } row } model) EntryMenu(model, row).ShowAt(control);
    }

    private static MenuItem Item(string header, Action action, bool enabled = true, string? icon = null)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }

    private static MenuFlyout EntryMenu(SectionLibraryViewModel model, SectionListRow row)
    {
        var choice = row.Choice!;
        void Select() => model.SelectedRow = row;
        var menu = new MenuFlyout();
        if (!choice.IsProject)
        {
            menu.Items.Add(Item(Strings.EditEntry, () => { Select(); model.EditCommand.Execute(null); }, model.EditCommand.CanExecute(null) || true));
        }
        menu.Items.Add(Item(choice.IsProject ? Strings.SaveToLibrary : Strings.SegmentDuplicate, () => { Select(); model.CopyCommand.Execute(null); }));
        if (!choice.IsProject)
        {
            menu.Items.Add(Item(choice.Entry.IsFavorite ? Strings.RemoveFromFavorites : Strings.AddToFavorites, () => _ = model.ToggleFavoriteAsync(choice)));
            var move = new MenuItem { Header = Strings.MoveToGroup };
            string? current = choice.Entry.GroupName;
            move.Items.Add(new MenuItem { Header = Strings.ByShape, IsEnabled = false, FontWeight = Avalonia.Media.FontWeight.SemiBold });
            move.Items.Add(Item($"{choice.Group}", () => _ = model.MoveToGroupAsync(choice, SectionGroupTarget.Shape), current is not null));
            move.Items.Add(new Separator());
            move.Items.Add(new MenuItem { Header = Strings.UserGroups, IsEnabled = false, FontWeight = Avalonia.Media.FontWeight.SemiBold });
            foreach (var group in model.OwnGroups)
                move.Items.Add(Item(group.Name, () => _ = model.MoveToGroupAsync(choice, new SectionGroupTarget.Existing(group)), !string.Equals(group.Name, current, StringComparison.Ordinal)));
            move.Items.Add(new Separator());
            move.Items.Add(Item(Strings.NewGroupEllipsis, () => _ = model.MoveToNewGroupAsync(choice)));
            menu.Items.Add(move);
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(Strings.Delete, () => { Select(); model.DeleteCommand.Execute(null); }));
        }
        return menu;
    }

    private static MenuFlyout GroupMenu(SectionLibraryViewModel model, SectionListRow row)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Item(Strings.RenameGroup, () => _ = model.RenameGroupAsync(row)));
        menu.Items.Add(Item(Strings.MoveGroupUp, () => _ = model.MoveGroupAsync(row, SectionGroupMove.Earlier), row.CanMoveUp));
        menu.Items.Add(Item(Strings.MoveGroupDown, () => _ = model.MoveGroupAsync(row, SectionGroupMove.Later), row.CanMoveDown));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Strings.DeleteGroupEllipsis, () => _ = model.DeleteGroupAsync(row)));
        return menu;
    }
}

// Drag and drop of entries onto groups (G2).
public partial class SectionLibraryView
{
    private static SectionListRow? RowAt(object? source) =>
        ((source as Control)?.FindAncestorOfType<ListBoxItem>(true))?.DataContext as SectionListRow;

    private void RowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _press = null;
        if (_model is null || _model.IsBusy || !e.GetCurrentPoint(SectionEntries).Properties.IsLeftButtonPressed) return;
        if ((e.Source as Control)?.FindAncestorOfType<Button>(true) is not null) return;
        if (RowAt(e.Source) is { Choice: { IsProject: false } } row) { _press = e; _dragged = row.Choice; _pressPoint = e.GetPosition(SectionEntries); }
    }

    private Point _pressPoint;

    private async void RowPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || _dragged is not { } choice) return;
        var delta = e.GetPosition(SectionEntries) - _pressPoint;
        if (Math.Abs(delta.X) < 6 && Math.Abs(delta.Y) < 6) return;
        _press = null;
        var item = new DataTransferItem();
        item.Set(EntryFormat, choice.Entry.Name);
        var data = new DataTransfer();
        data.Add(item);
        try { await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Move); }
        finally { ClearHint(); _dragged = null; }
    }

    private void RowDragOver(object? sender, DragEventArgs e)
    {
        var row = RowAt(e.Source);
        var target = _model is not null && _dragged is not null && row is not null ? _model.DropTargetFor(_dragged, row) : null;
        e.DragEffects = target is null ? DragDropEffects.None : DragDropEffects.Move;
        e.Handled = true;
        ClearHint();
        if (target is null || (e.Source as Control)?.FindAncestorOfType<ListBoxItem>(true) is not { } container) return;
        _hinted = container;
        ToolTip.SetTip(container, SectionLibraryViewModel.DropHint(row!));
        ToolTip.SetIsOpen(container, true);
    }

    private void ClearHint()
    {
        if (_hinted is null) return;
        ToolTip.SetIsOpen(_hinted, false);
        ToolTip.SetTip(_hinted, null);
        _hinted = null;
    }

    private async void RowDrop(object? sender, DragEventArgs e)
    {
        ClearHint();
        e.Handled = true;
        var row = RowAt(e.Source);
        if (_model is null || _dragged is not { } choice || row is null) return;
        _dragged = null;
        if (_model.DropTargetFor(choice, row) is { } target) await _model.MoveToGroupAsync(choice, target);
    }
}
