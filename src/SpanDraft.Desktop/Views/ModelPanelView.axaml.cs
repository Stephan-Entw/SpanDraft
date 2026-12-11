using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SpanDraft.Desktop.Views;

public partial class ModelPanelView : UserControl
{
    public ModelPanelView()
    {
        InitializeComponent();
    }

    // The whole row is the button. It opens the same flyout as the entity in the drawing, at the entity.
    private void EntityNameClicked(object? sender, RoutedEventArgs e) =>
        OverviewEntityActions.EntityNameClicked(DataContext, sender, e);
}
