using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

public partial class WorkspaceForm : UserControl
{
    public WorkspaceForm() => InitializeComponent();

    internal Task<bool> Open(ContentControl host, string title, Control body, MaterialEditorViewModel? material = null, Func<string, Task<bool>>? discard = null)
    {
        if (host.IsVisible) throw new InvalidOperationException("The workspace already has a modal form.");
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var previous = TopLevel.GetTopLevel(host)?.FocusManager?.GetFocusedElement() as Control;
        Frame.Width = material is null ? 520 : 410;
        Heading.Text = title;
        Body.Content = body;
        ScopeHint.IsVisible = material is not null;
        ScopeHint.Text = material?.Scope;
        Accept.Content = material?.ConfirmLabel ?? Strings.Apply;
        if (material is null) Accept.Click += (_, _) => Finish(true);
        else
        {
            Accept.Command = material.ConfirmCommand;
            material.CloseRequested += Finish;
        }
        bool asking = false;
        Dismiss.Click += (_, _) => Cancel();
        KeyDown += (_, e) =>
        {
            if (e.Handled || e.Key != Key.Escape) return;
            e.Handled = true;
            Cancel();
        };
        host.Content = this;
        host.IsVisible = true;
        Dispatcher.UIThread.Post(() => body.GetVisualDescendants().OfType<TextBox>().FirstOrDefault()?.Focus(NavigationMethod.Tab),
            DispatcherPriority.Loaded);
        return completion.Task;

        async void Cancel()
        {
            if (asking || material?.IsBusy == true) return;
            if (material is { IsManagement: true, HasPendingChanges: true } && discard is not null)
            {
                asking = true;
                try { if (!await discard(title)) return; }
                finally { asking = false; }
            }
            if (material is null) Finish(false);
            else material.CancelCommand.Execute(null);
        }
        void Finish(bool accepted)
        {
            if (material is not null) material.CloseRequested -= Finish;
            host.IsVisible = false;
            host.Content = null;
            if (previous?.IsEffectivelyVisible == true) previous.Focus();
            completion.TrySetResult(accepted);
        }
    }
}
