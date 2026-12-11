using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// A collapsible group of the model panel (concept §3, spec §5): a header with a chevron on the left and the title. It
/// shows no count and no preview: an empty group is hidden, and the list itself shows its entities. An optional action
/// link sits at the right end of the header.
/// The content is the group's list; it is hidden while the group is collapsed.
/// </summary>
public sealed class ModelGroup : ContentControl
{
    public static readonly StyledProperty<string> TitleProperty = AvaloniaProperty.Register<ModelGroup, string>(nameof(Title), "");
    public static readonly StyledProperty<bool> IsCollapsedProperty = AvaloniaProperty.Register<ModelGroup, bool>(nameof(IsCollapsed));
    public static readonly StyledProperty<bool> ShowActionProperty = AvaloniaProperty.Register<ModelGroup, bool>(nameof(ShowAction));
    public static readonly StyledProperty<string?> ActionTextProperty = AvaloniaProperty.Register<ModelGroup, string?>(nameof(ActionText));
    public static readonly StyledProperty<ICommand?> ActionCommandProperty = AvaloniaProperty.Register<ModelGroup, ICommand?>(nameof(ActionCommand));

    private Button? _header;

    public string Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public bool IsCollapsed { get => GetValue(IsCollapsedProperty); set => SetValue(IsCollapsedProperty, value); }
    /// <summary>Whether the header shows the action link at its right end.</summary>
    public bool ShowAction { get => GetValue(ShowActionProperty); set => SetValue(ShowActionProperty, value); }
    public string? ActionText { get => GetValue(ActionTextProperty); set => SetValue(ActionTextProperty, value); }
    public ICommand? ActionCommand { get => GetValue(ActionCommandProperty); set => SetValue(ActionCommandProperty, value); }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_header is not null) _header.Click -= ToggleClicked;
        _header = e.NameScope.Find<Button>("PART_Header");
        if (_header is not null) _header.Click += ToggleClicked;
    }

    private void ToggleClicked(object? sender, RoutedEventArgs e) => IsCollapsed = !IsCollapsed;
}
