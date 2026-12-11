using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SpanDraft.Desktop.Views;

public partial class ResultsPanelView : UserControl
{
    public ResultsPanelView() => InitializeComponent();

    private void EntityNameClicked(object? sender, RoutedEventArgs e) =>
        OverviewEntityActions.EntityNameClicked(DataContext, sender, e);
}
