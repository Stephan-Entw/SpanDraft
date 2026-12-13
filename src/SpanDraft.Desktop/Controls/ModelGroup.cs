using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Controls.Presenters;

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
    public static readonly StyledProperty<string?> ActionLabelProperty = AvaloniaProperty.Register<ModelGroup, string?>(nameof(ActionLabel));
    public string? ActionLabel { get => GetValue(ActionLabelProperty); set => SetValue(ActionLabelProperty, value); }
    public static readonly StyledProperty<ICommand?> ActionCommandProperty = AvaloniaProperty.Register<ModelGroup, ICommand?>(nameof(ActionCommand));

    internal static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<ModelGroup, double>(nameof(Progress), 1);
    internal double Progress => GetValue(ProgressProperty);
    private Button? _header;
    private GroupContentPresenter? _body;
    private Border? _root;
    private StackPanel? _stack;
    private double _spacing;
    private readonly RotateTransform _rotation = new();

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
        _root = e.NameScope.Find<Border>("PART_Root");
        _stack = _root?.Child as StackPanel;
        _spacing = _stack?.Spacing ?? 0;
        _body = e.NameScope.Find<GroupContentPresenter>("PART_Content");
        if (e.NameScope.Find<PathIcon>("PART_Chevron") is { } icon) icon.RenderTransform = _rotation;
        UpdateFrame();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (PanelMotion.Enabled) Transitions = PanelMotion.RevealGroup();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCollapsedProperty)
        {
            SetValue(ProgressProperty, IsCollapsed ? 0d : 1d);
            UpdateFrame();
        }
        else if (change.Property == ProgressProperty) UpdateFrame();
    }

    private void UpdateFrame()
    {
        _rotation.Angle = 90 * Progress;
        if (_body is null) return;
        _body.IsVisible = Progress > 0;
        if (_root is not null) _root.Padding = new Thickness(0, 9 + Progress);
        if (_stack is not null) _stack.Spacing = _spacing * Progress;
        _body.IsHitTestVisible = !IsCollapsed;
        _body.Opacity = Math.Min(1, Progress * 1.6);
        _body.Reveal(Progress);
    }

    private void ToggleClicked(object? sender, RoutedEventArgs e) => IsCollapsed = !IsCollapsed;
}

/// <summary>Measure the complete list even mid-transition so changes to the rows cannot leave a stale height.</summary>
public sealed class GroupContentPresenter : ContentPresenter
{
    private double _progress = 1;
    private double _height;

    internal void Reveal(double progress)
    {
        _progress = progress;
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        _height = size.Height;
        return size.WithHeight(_height * _progress);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        base.ArrangeOverride(finalSize.WithHeight(Math.Max(_height, finalSize.Height)));
        return finalSize;
    }
}
