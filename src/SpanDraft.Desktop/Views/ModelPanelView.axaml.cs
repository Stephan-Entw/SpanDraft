using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SpanDraft.Desktop.Views;

public partial class ModelPanelView : UserControl
{
    public ModelPanelView()
    {
        InitializeComponent();
        if (!Controls.PanelMotion.Enabled) return;
        Loaded += (_, _) => ObserveEditor();
        Unloaded += (_, _) => StopObserving();
        DataContextChanged += (_, _) => { if (IsLoaded) ObserveEditor(); };
    }

    // The whole row is the button. It opens the same flyout as the entity in the drawing, at the entity.
    private void EntityNameClicked(object? sender, RoutedEventArgs e) =>
        OverviewEntityActions.EntityNameClicked(DataContext, sender, e);
}
