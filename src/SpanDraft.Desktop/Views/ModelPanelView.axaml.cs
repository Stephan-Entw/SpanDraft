using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SpanDraft.Desktop.Views;

public partial class ModelPanelView : UserControl
{
    public ModelPanelView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => { LayoutUpdated += RefreshSegmentRejection; FollowEditor(); };
        DetachedFromVisualTree += (_, _) => { LayoutUpdated -= RefreshSegmentRejection; FollowEditor(detach: true); };
        DataContextChanged += (_, _) => { if (TopLevel.GetTopLevel(this) is not null) FollowEditor(); };
        if (!Controls.PanelMotion.Enabled) return;
        Loaded += (_, _) => ObserveEditor();
        Unloaded += (_, _) => StopObserving();
        DataContextChanged += (_, _) => { if (IsLoaded) ObserveEditor(); };
    }

    internal void ShowDraft(ViewModels.ProjectSetupViewModel setup)
    {
        DataContext = setup.HostEditor;
        ModelPanelCollapseButton.IsEnabled = false;
        BeamGroup.ActionText = "+";
        BeamGroup.ActionLabel = SpanDraft.Desktop.Resources.Strings.SegmentAdd;
        BeamGroup.ActionCommand = setup.AddSegmentCommand;
        SegmentTable.ItemsSource = setup.Cards;
        ModelScroll.ScrollChanged += (_, e) =>
        {
            if (e.ExtentDelta.Y != 0) RevealSegment(setup.SelectedSegmentIndex);
        };
        PanelLength.Bind(TextBlock.TextProperty, new Avalonia.Data.Binding(nameof(setup.TotalText)) { Source = setup });
        foreach (var group in new[] { SupportsGroup, MomentReleaseGroup, PointLoadGroup, DistributedLoadGroup, SelfWeightGroup })
            group.IsEnabled = false;
    }

    internal void RevealSegment(int index)
    {
        if (SegmentTable.ContainerFromIndex(index) is not Control row ||
            row.TranslatePoint(default, ModelScroll) is not { } origin) return;
        var delta = origin.Y < 0 ? origin.Y : Math.Max(0, origin.Y + row.Bounds.Height - ModelScroll.Viewport.Height);
        ModelScroll.Offset += new Avalonia.Vector(0, delta);
    }

    private void BindSegmentMenu(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not Button { Flyout: MenuFlyout menu } button) return;
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            Func<ViewModels.SetupSegmentCard, ViewModels.ActionCommand> action = item.Tag switch
            {
                "InsertBefore" => card => card.InsertBeforeCommand,
                "InsertAfter" => card => card.InsertAfterCommand,
                "Duplicate" => card => card.DuplicateCommand,
                "Remove" => card => card.RemoveCommand,
                _ => throw new InvalidOperationException()
            };
            item.Command = button.DataContext is ViewModels.SetupSegmentCard draft ? action(draft)
                : new ViewModels.ActionCommand(() =>
                {
                    if (button.DataContext is not State.ProjectOverviewSegment segment ||
                        TopLevel.GetTopLevel(this)?.DataContext is not ViewModels.MainWindowViewModel main ||
                        main.Mode != ViewModels.MainViewMode.Editor || main.Editor is not { } editor) return;
                    // Removing and copying need no input: they change the model at once. A new segment does.
                    if (item.Tag is "Remove") { editor.RemoveSegment(segment.Id); return; }
                    if (item.Tag is "Duplicate") { editor.DuplicateSegment(segment.Id); return; }
                    main.EditProject(segment.Id);
                    if (main.Mode == ViewModels.MainViewMode.ProjectSetup && main.Setup.SelectedCard.Id == segment.Id)
                        action(main.Setup.SelectedCard).Execute(null);
                }, () => item.Tag is not "Remove" || SegmentTable.ItemCount > 1);
        }
    }

    private ViewModels.EditorViewModel? _followed;
    private ViewModels.SegmentOperation? _shownOperation;
    private Guid _shownSegment;

    private void FollowEditor(bool detach = false)
    {
        if (_followed is { } previous) previous.PropertyChanged -= EditorChanged;
        _followed = detach ? null : DataContext as ViewModels.EditorViewModel;
        if (_followed is { } next) next.PropertyChanged += EditorChanged;
        RefreshSegmentRejection(null, EventArgs.Empty);
    }

    // The rows are rebuilt with the model; place the flyout once they are there.
    private void EditorChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_followed?.SegmentRejection is not null || SegmentRejectionPopup.IsOpen)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => RefreshSegmentRejection(null, EventArgs.Empty));
    }

    /// <summary>
    /// Shows the open refusal beside its row. It steps aside while an element's own flyout is open or its row is not
    /// in view, and comes back afterwards.
    /// </summary>
    private void RefreshSegmentRejection(object? sender, EventArgs e)
    {
        var editor = _followed;
        var rejection = editor?.SegmentRejection;
        if (rejection is null && !SegmentRejectionPopup.IsOpen && _shownOperation is null) return;
        Button? row = null;
        foreach (var button in SegmentTable.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "SegmentRowButton"))
        {
            bool target = button.DataContext is State.ISegmentRow segment && segment.Id == rejection?.SegmentId;
            button.Classes.Set("pending", target);
            if (target) row = button;
        }
        bool show = rejection is not null && row is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true }
            && row.TranslatePoint(default, ModelScroll) is { } origin
            && origin.Y + row.Bounds.Height > 0 && origin.Y < ModelScroll.Bounds.Height
            && editor is { IsSupportFlyoutVisible: false, IsLoadFlyoutVisible: false, IsDistributedLoadFlyoutVisible: false,
                IsMomentReleaseFlyoutVisible: false, IsSelfWeightFlyoutVisible: false };
        // Focus moves only for a new refusal, never when the flyout merely comes back.
        bool isNew = rejection is not null && (rejection.Operation != _shownOperation || rejection.SegmentId != _shownSegment);
        _shownOperation = rejection?.Operation;
        _shownSegment = rejection?.SegmentId ?? Guid.Empty;
        // The last content stays while the flyout fades out.
        if (rejection is not null && !ReferenceEquals(SegmentRejectionCard.DataContext, rejection))
        {
            SegmentRejectionCard.DataContext = rejection;
        }
        if (rejection is not null) SegmentRejectionCard.IsEnabled = !editor!.IsBusy;
        if (!show)
        {
            if (SegmentRejectionPopup.IsOpen) Controls.EditorMotion.SetOpen(SegmentRejectionPopup, false);
            return;
        }
        bool opens = !SegmentRejectionPopup.IsOpen;
        if (!ReferenceEquals(SegmentRejectionPopup.PlacementTarget, row))
        {
            SegmentRejectionPopup.IsOpen = false;
            SegmentRejectionPopup.PlacementTarget = row;
        }
        SegmentRejectionPopup.IsOpen = true;
        if (opens && Controls.PanelMotion.Enabled) Controls.EditorMotion.OpenBeside(SegmentRejectionPopup);
        // After the menu has given the focus back; Enter must not delete.
        if (isNew) Avalonia.Threading.Dispatcher.UIThread.Post(() => CancelSegmentRejectionButton.Focus(),
            Avalonia.Threading.DispatcherPriority.Background);
    }

    private void SegmentRejectionKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key != Avalonia.Input.Key.Escape || DataContext is not ViewModels.EditorViewModel editor) return;
        editor.EscapeEditor();
        e.Handled = true;
    }

    private void ConfirmSegmentRemovalClicked(object? sender, RoutedEventArgs e) =>
        (DataContext as ViewModels.EditorViewModel)?.ConfirmSegmentRemoval();

    private void CancelSegmentRejectionClicked(object? sender, RoutedEventArgs e) =>
        (DataContext as ViewModels.EditorViewModel)?.ClearSegmentRejection();

    private void SegmentContextRequested(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: State.ISegmentRow card }) return;
        var menu = SegmentTable.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Name == "RowMenu" && b.DataContext == card);
        if (menu?.Flyout is null) return;
        menu.Flyout.ShowAt(menu);
        e.Handled = true;
    }

    private void SegmentClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ViewModels.SetupSegmentCard card }) card.Select();
        else if (sender is Button { DataContext: State.ProjectOverviewSegment segment }
            && TopLevel.GetTopLevel(this)?.DataContext is ViewModels.MainWindowViewModel main)
            main.EditProject(segment.Id);
    }

    // The whole row is the button. It opens the same flyout as the entity in the drawing, at the entity.
    private void EntityNameClicked(object? sender, RoutedEventArgs e) =>
        OverviewEntityActions.EntityNameClicked(DataContext, sender, e);
}
