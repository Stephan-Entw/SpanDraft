using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>
/// The right pane of the section library and the project section editor: header, technical drawing, value table,
/// messages and the actions of the current context. It works on the shared <see cref="SectionLibraryViewModel"/>.
/// </summary>
public partial class SectionDetailView : UserControl
{
    public SectionDetailView()
    {
        InitializeComponent();
        LayoutUpdated += (_, _) => FitDrawing();
        DataContextChanged += (_, _) => Attach();
    }

    private SectionLibraryViewModel? _model;
    private bool _nameEditing;
    private SectionDefinitionViewModel? Editor => (DataContext as SectionLibraryViewModel)?.Editor;

    private void Attach()
    {
        if (_model is not null) _model.PropertyChanged -= ModelChanged;
        _model = DataContext as SectionLibraryViewModel;
        _nameEditing = _model?.IsNameEditing == true;
        if (_model is not null) _model.PropertyChanged += ModelChanged;
    }

    /// <summary>The pencil starts the name edit: the field takes the focus with its text selected.</summary>
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SectionLibraryViewModel.IsNameEditing) || _model is null) return;
        // The property is notified with every change of the draft, so only the start of the edit counts: selecting the text
        // again while typing would let each character replace the one before.
        bool editing = _model.IsNameEditing;
        bool started = editing && !_nameEditing;
        _nameEditing = editing;
        if (!started || _model.Editor is not { } editor) return;
        // The job belongs to this edit of this editor: another editor or the end of the edit leaves it without effect.
        Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(Editor, editor) || !editor.IsEditingName || !NameBox.IsEffectivelyVisible) return;
            NameBox.Focus(NavigationMethod.Tab);
            NameBox.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    // ---- the name area: field, reset and apply -----------------------------------------------------------------------------

    /// <summary>Whether an element belongs to the name area, whose members hand the focus to each other without ending the edit.</summary>
    private bool IsInNameArea(object? element) => element is Visual visual
        && new Visual[] { NameBox, ResetNameButton, ApplyNameButton }.Any(member => ReferenceEquals(member, visual) || member.IsVisualAncestorOf(visual));

    /// <summary>
    /// Any member of the area lost the focus. The focus manager already names the new owner here: a member is no end of the
    /// edit, anything else is, with the commit semantics of the editor.
    /// </summary>
    private void NameAreaLostFocus(object? sender, RoutedEventArgs e)
    {
        if (IsInNameArea(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement())) return;
        EditorInput.NameLostFocus(Editor);
    }

    private void NameKeyDown(object? sender, KeyEventArgs e)
    {
        if (EditorInput.NameKeyDown(Editor, e)) FocusPencil(NavigationMethod.Tab);
    }

    /// <summary>Reset or apply, by mouse or keyboard: the command of the button runs and a finished edit returns the focus to the pencil.</summary>
    private void NameActionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Command: { } command } || Editor is not { } editor) return;
        e.Handled = true;
        if (!command.CanExecute(null)) return;
        command.Execute(null);
        // A refused name leaves the edit open and the field to correct it.
        if (editor.IsEditingName) NameBox.Focus(NavigationMethod.Unspecified);
        else FocusPencil(NavigationMethod.Unspecified);
    }

    /// <summary>The edit was ended on purpose (confirm, reset, cancel) from inside the area: the focus goes to the pencil that is shown again.</summary>
    private void FocusPencil(NavigationMethod method)
    {
        if (EditNameButton.IsEffectivelyVisible && EditNameButton.IsEnabled) EditNameButton.Focus(method);
    }

    /// <summary>
    /// Escape cancels the name edit, wherever the focus is. The focus returns to the pencil only when it was inside the name area;
    /// in another field it stays.
    /// </summary>
    internal bool CancelNameEdit(object? source)
    {
        if (Editor is not { IsEditingName: true } editor) return false;
        bool inside = IsInNameArea(source) || IsInNameArea(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement());
        editor.CancelNameEdit();
        if (inside && !editor.IsEditingName) FocusPencil(NavigationMethod.Tab);
        return true;
    }

    /// <summary>The drawing takes the height that header, values and storage leave free, so the pane does not scroll
    /// while there is room; below its minimum the pane scrolls instead of shrinking the technical drawing further.</summary>
    /// <summary>Upper bound of the drawing height: compact shapes (circle, hollow sections) would otherwise grow with the pane width.</summary>
    private const double MaxDrawingHeight = 220;
    private const double MinDrawingHeight = 182;

    private void FitDrawing()
    {
        if (!Drawing.IsVisible || DetailScroll.Viewport.Height <= 0) return;
        double others = DetailBody.Bounds.Height - Drawing.Bounds.Height;
        if (Drawing.HeightAtFullWidth(Drawing.Bounds.Width) is not { } natural) return;
        // Never higher than the full width needs (values and storage follow directly), never below what the control can draw.
        double height = Math.Floor(Math.Max(MinDrawingHeight, Math.Min(MaxDrawingHeight, Math.Min(natural, DetailScroll.Viewport.Height - others))));
        if (Math.Abs(Drawing.Height - height) >= 1) Drawing.Height = height;
    }

    private async void DetailStarClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is SectionLibraryViewModel { IsEditing: true } editing) { editing.ToggleDetailFavorite(); return; }
        if (DataContext is SectionLibraryViewModel { Selected: { } choice } model) await model.ToggleFavoriteAsync(choice);
    }

    private void CancelEditClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SectionLibraryViewModel model) _ = model.TryLeaveEditAsync();
    }

    private void DetailMenuClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control control && DataContext is SectionLibraryViewModel { SelectedRow: { } row } model) SectionLibraryView.EntryMenu(model, row).ShowAt(control);
    }
}
