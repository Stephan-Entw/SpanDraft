using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

public partial class MaterialSelectionView : UserControl
{
    private MaterialSelectionViewModel? _model;
    private Vector _browseOffset;
    private MaterialSelectionItem? _browseSelection;
    public MaterialSelectionView()
    {
        InitializeComponent();
        MaterialSearchInput.SizeChanged += (_, e) =>
            MaterialSearchInput.PlaceholderText = e.NewSize.Width >= 320 ? Strings.MaterialSearchHint : Strings.PickerSearch;
        KeyDown += (_, e) =>
        {
            if (!e.Handled && e.Key == Key.Escape && _model is { IsManagement: true, CanBrowse: true })
            {
                e.Handled = true;
                _model.BackCommand.Execute(null);
            }
        };
        MaterialEntries.AddHandler(KeyDownEvent, EntriesKeyDown, RoutingStrategies.Tunnel);
        MaterialEntries.AddHandler(Button.ClickEvent, HeaderClicked);
        MaterialEntries.ContainerPrepared += (_, e) => MarkHeader(e.Container, e.Index);
        MaterialEntries.ContainerIndexChanged += (_, e) => MarkHeader(e.Container, e.NewIndex);
        DataContextChanged += (_, _) => Observe();
        AttachedToVisualTree += (_, _) => Observe();
        DetachedFromVisualTree += (_, _) => { if (_model is not null) _model.PropertyChanged -= ModelChanged; _model = null; };
    }
    private void MarkHeader(Control container, int index)
    {
        bool header = MaterialEntries.Items[index] is MaterialGroupRow;
        container.Classes.Set("groupHeader", header);
        // The header's button takes the focus; its container is not a selectable row.
        container.Focusable = !header;
    }
    /// <summary>Changing the rows can replace the header's container; its button gets the focus back.</summary>
    private void HeaderClicked(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not Button { DataContext: MaterialGroupRow group, IsFocused: true } button) return;
        var method = button.Classes.Contains(":focus-visible") ? NavigationMethod.Directional : NavigationMethod.Unspecified;
        Dispatcher.UIThread.Post(() =>
        {
            if (_model?.Rows.IndexOf(group) is not (>= 0 and var index)) return;
            MaterialEntries.ScrollIntoView(index);
            MaterialEntries.ContainerFromIndex(index)?.GetVisualDescendants().OfType<Button>().FirstOrDefault()?.Focus(method);
        });
    }
    private void Observe()
    {
        if (_model is not null) _model.PropertyChanged -= ModelChanged;
        _model = DataContext as MaterialSelectionViewModel;
        if (_model is not null) _model.PropertyChanged += ModelChanged;
    }
    private ScrollViewer? ListScroll => MaterialEntries.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MaterialSelectionViewModel.IsEditing) || _model is not { } model) return;
        if (model.IsEditing)
        {
            _browseOffset = ListScroll?.Offset ?? default;
            _browseSelection = model.SelectedEntry;
        }
        Dispatcher.UIThread.Post(() =>
        {
            if (_model != model || TopLevel.GetTopLevel(this) is null) return;
            if (!model.IsEditing)
            {
                if (ReferenceEquals(_browseSelection, model.SelectedEntry) && ListScroll is { } scroll) scroll.Offset = _browseOffset;
                if (model.SelectedEntry is { } selected)
                {
                    if (!ReferenceEquals(_browseSelection, selected)) MaterialEntries.ScrollIntoView(selected);
                    (MaterialEntries.ContainerFromItem(selected) ?? MaterialEntries).Focus(NavigationMethod.Tab);
                }
                else MaterialSearchInput.Focus(NavigationMethod.Tab);
            }
        });
    }
    private void SearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || DataContext is not MaterialSelectionViewModel { IsBusy: false } model) return;
        e.Handled = true;
        model.SelectedEntry = model.VisibleEntries.FirstOrDefault();
        if (model.SelectedEntry is not { } selected) { MaterialEntries.Focus(NavigationMethod.Tab); return; }
        MaterialEntries.ScrollIntoView(selected);
        Dispatcher.UIThread.Post(() => (MaterialEntries.ContainerFromItem(selected) ?? MaterialEntries).Focus(NavigationMethod.Tab));
    }
    private void EntriesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Source is not Control source ||
            (source as ListBoxItem ?? source.FindAncestorOfType<ListBoxItem>()) is not { } row) return;
        int index = MaterialEntries.IndexFromContainer(row);
        if (index < 0) return;
        int last = MaterialEntries.ItemCount - 1;
        int page = Math.Max(1, (int)((ListScroll?.Viewport.Height ?? 0) / Math.Max(1, row.Bounds.Height)) - 1);
        int? target = e.Key switch
        {
            Key.Up => index - 1,
            Key.Down => index + 1,
            Key.Home => 0,
            Key.End => last,
            Key.PageUp => index - page,
            Key.PageDown => index + page,
            _ => null
        };
        if (target is { } next)
        {
            e.Handled = true;
            FocusRow(Math.Clamp(next, 0, last));
        }
        // Enter on a header belongs to its button.
        else if (e.Key == Key.Enter && !row.Classes.Contains("groupHeader")) { e.Handled = true; UseSelected(); }
    }
    /// <summary>Moves through headers and materials; only a material becomes the selection.</summary>
    private void FocusRow(int index)
    {
        MaterialEntries.ScrollIntoView(index);
        if (MaterialEntries.ContainerFromIndex(index) is not { } container) return;
        if (MaterialEntries.Items[index] is MaterialSelectionItem item)
        {
            if (_model is not null) _model.SelectedEntry = item;
            container.Focus(NavigationMethod.Directional);
        }
        else container.GetVisualDescendants().OfType<Button>().FirstOrDefault()?.Focus(NavigationMethod.Directional);
    }
    private void EntriesDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is not Control source || (source as ListBoxItem ?? source.FindAncestorOfType<ListBoxItem>()) is not { } row ||
            row.Classes.Contains("groupHeader")) return;
        e.Handled = true; UseSelected();
    }
    private void UseSelected()
    {
        if (DataContext is not MaterialSelectionViewModel model) return;
        var command = model.IsManagement ? model.EditSelectedCommand : model.UseSelectedCommand;
        if (command.CanExecute(null)) command.Execute(null);
    }
}
