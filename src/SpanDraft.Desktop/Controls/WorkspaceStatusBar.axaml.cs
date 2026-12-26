using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.MarkupExtensions;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// One status line at the bottom of a window: the current processing state on the left, an optional
/// indeterminate progress indicator, short context on the right and, while work runs, a cancel action. The state can be an
/// error and can offer one action that belongs to it.
/// The owner supplies all state; the bar keeps none of its own.
/// </summary>
public sealed partial class WorkspaceStatusBar : UserControl
{
    public static readonly StyledProperty<string?> StatusTextProperty = AvaloniaProperty.Register<WorkspaceStatusBar, string?>(nameof(StatusText));
    public static readonly StyledProperty<string?> ContextTextProperty = AvaloniaProperty.Register<WorkspaceStatusBar, string?>(nameof(ContextText));
    public static readonly StyledProperty<bool> IsBusyProperty = AvaloniaProperty.Register<WorkspaceStatusBar, bool>(nameof(IsBusy));
    public static readonly StyledProperty<ICommand?> CancelCommandProperty = AvaloniaProperty.Register<WorkspaceStatusBar, ICommand?>(nameof(CancelCommand));
    public static readonly StyledProperty<string?> CancelTextProperty = AvaloniaProperty.Register<WorkspaceStatusBar, string?>(nameof(CancelText));
    public static readonly StyledProperty<bool> IsErrorProperty = AvaloniaProperty.Register<WorkspaceStatusBar, bool>(nameof(IsError));
    public static readonly StyledProperty<bool> IsActionOfferedProperty = AvaloniaProperty.Register<WorkspaceStatusBar, bool>(nameof(IsActionOffered));
    public static readonly StyledProperty<ICommand?> ActionCommandProperty = AvaloniaProperty.Register<WorkspaceStatusBar, ICommand?>(nameof(ActionCommand));
    public static readonly StyledProperty<string?> ActionTextProperty = AvaloniaProperty.Register<WorkspaceStatusBar, string?>(nameof(ActionText));

    public WorkspaceStatusBar()
    {
        InitializeComponent();
        Update();
    }

    public string? StatusText { get => GetValue(StatusTextProperty); set => SetValue(StatusTextProperty, value); }
    public string? ContextText { get => GetValue(ContextTextProperty); set => SetValue(ContextTextProperty, value); }
    public bool IsBusy { get => GetValue(IsBusyProperty); set => SetValue(IsBusyProperty, value); }
    public ICommand? CancelCommand { get => GetValue(CancelCommandProperty); set => SetValue(CancelCommandProperty, value); }
    public string? CancelText { get => GetValue(CancelTextProperty); set => SetValue(CancelTextProperty, value); }

    public bool IsError { get => GetValue(IsErrorProperty); set => SetValue(IsErrorProperty, value); }
    public bool IsActionOffered { get => GetValue(IsActionOfferedProperty); set => SetValue(IsActionOfferedProperty, value); }
    public ICommand? ActionCommand { get => GetValue(ActionCommandProperty); set => SetValue(ActionCommandProperty, value); }
    public string? ActionText { get => GetValue(ActionTextProperty); set => SetValue(ActionTextProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StatusTextProperty || change.Property == ContextTextProperty || change.Property == IsBusyProperty
            || change.Property == CancelCommandProperty || change.Property == CancelTextProperty
            || change.Property == IsErrorProperty || change.Property == IsActionOfferedProperty || change.Property == ActionCommandProperty || change.Property == ActionTextProperty)
            Update();
    }

    private void Update()
    {
        if (StatusLabel is null) return;
        StatusLabel.Text = StatusText;
        // A long explanation can be cut off in a small window.
        ToolTip.SetTip(StatusLabel, string.IsNullOrEmpty(StatusText) ? null : StatusText);
        if (IsError) StatusLabel[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("Error");
        else StatusLabel.ClearValue(TextBlock.ForegroundProperty);
        bool offered = IsActionOffered && !IsBusy && ActionCommand is not null;
        StatusArea.ColumnDefinitions[0].Width = offered ? GridLength.Auto : GridLength.Star;
        StatusArea.ColumnDefinitions[1].Width = offered ? GridLength.Star : GridLength.Auto;
        StatusActionButton.IsVisible = offered;
        StatusActionButton.Content = ActionText;
        StatusActionButton.Command = ActionCommand;
        AutomationProperties.SetName(StatusActionButton, ActionText);
        ContextLabel.Text = ContextText;
        ToolTip.SetTip(ContextLabel, string.IsNullOrEmpty(ContextText) ? null : ContextText);
        BusyIndicator.IsVisible = IsBusy;
        CancelOperationButton.Content = CancelText;
        CancelOperationButton.Command = CancelCommand;
        CancelOperationButton.IsVisible = IsBusy && CancelCommand is not null && !string.IsNullOrEmpty(CancelText);
        AutomationProperties.SetName(CancelOperationButton, CancelText);
        ToolTip.SetTip(CancelOperationButton, CancelText);
    }
}
