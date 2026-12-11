using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop;

/// <summary>
/// Owned modal dialog that asks for new names of entities whose names are reserved for self-weight. It returns the
/// validated mapping, or null on Cancel, Escape and the title-bar button.
/// </summary>
public partial class EntityNamesResolutionWindow : Window
{
    private bool _answered;

    public EntityNamesResolutionWindow() => InitializeComponent();

    /// <param name="shutdownAuthorized">True once a system shutdown closes every window: nothing may keep this one open.</param>
    public EntityNamesResolutionWindow(EntityNamesResolutionViewModel model, Func<bool>? shutdownAuthorized = null) : this()
    {
        DataContext = model;
        Model = model;
        CancelNameResolutionButton.Click += (_, _) => Answer(null);
        ConfirmNameResolutionButton.Click += (_, _) => { if (model.Confirm() is { } mapping) Answer(mapping); };
        Opened += (_, _) =>
        {
            if (Screens.ScreenFromWindow(this) is { } screen)
                MaxHeight = screen.WorkingArea.Height / screen.Scaling;
            Dispatcher.UIThread.Post(() => this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault()
                ?.Focus(NavigationMethod.Tab));
        };
        // The title-bar button and a platform close answer like Cancel; nothing else is ever returned.
        Closing += (_, e) =>
        {
            if (_answered || Workspaces.PlatformCloseRequest.IsPlatform(e) || shutdownAuthorized?.Invoke() == true) return;
            e.Cancel = true;
            Answer(null);
        };
    }

    public EntityNamesResolutionViewModel? Model { get; }

    private void Answer(IReadOnlyDictionary<Guid, string>? mapping)
    {
        if (_answered) return;
        _answered = true;
        Close(mapping);
    }
}
