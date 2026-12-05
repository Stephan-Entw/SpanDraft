using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// One status line at the bottom of a window: the current processing state on the left, an optional
/// indeterminate progress indicator, short context on the right and, while work runs, a cancel action.
/// The owner supplies all state; the bar keeps none of its own.
/// </summary>
public sealed partial class WorkspaceStatusBar : UserControl
{
    public static readonly StyledProperty<string?> StatusTextProperty = AvaloniaProperty.Register<WorkspaceStatusBar, string?>(nameof(StatusText));
    public static readonly StyledProperty<string?> ContextTextProperty = AvaloniaProperty.Register<WorkspaceStatusBar, string?>(nameof(ContextText));
    public static readonly StyledProperty<bool> IsBusyProperty = AvaloniaProperty.Register<WorkspaceStatusBar, bool>(nameof(IsBusy));
    public static readonly StyledProperty<ICommand?> CancelCommandProperty = AvaloniaProperty.Register<WorkspaceStatusBar, ICommand?>(nameof(CancelCommand));
    public static readonly StyledProperty<string?> CancelTextProperty = AvaloniaProperty.Register<WorkspaceStatusBar, string?>(nameof(CancelText));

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

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StatusTextProperty || change.Property == ContextTextProperty || change.Property == IsBusyProperty
            || change.Property == CancelCommandProperty || change.Property == CancelTextProperty)
            Update();
    }

    private void Update()
    {
        if (StatusLabel is null) return;
        StatusLabel.Text = StatusText;
        ContextLabel.Text = ContextText;
        BusyIndicator.IsVisible = IsBusy;
        CancelOperationButton.Content = CancelText;
        CancelOperationButton.Command = CancelCommand;
        CancelOperationButton.IsVisible = IsBusy && CancelCommand is not null && !string.IsNullOrEmpty(CancelText);
        AutomationProperties.SetName(CancelOperationButton, CancelText);
        ToolTip.SetTip(CancelOperationButton, CancelText);
    }
}
