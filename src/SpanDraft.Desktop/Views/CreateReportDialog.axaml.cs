using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>Asks for the project information before the report preview opens, as a sheet over the dimmed workspace.</summary>
public partial class CreateReportDialog : UserControl
{
    public CreateReportDialog() => InitializeComponent();

    internal Task<bool> Open(ContentControl host, ProjectInfoEditor editor)
    {
        if (host.IsVisible) throw new InvalidOperationException("The workspace already has a modal form.");
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var previous = TopLevel.GetTopLevel(host)?.FocusManager?.GetFocusedElement() as Control;
        foreach (var (box, input) in new[] { (TitleInput, editor.CalculationTitleInput), (AuthorInput, editor.AuthorInput),
                     (ProjectInput, editor.ProjectTitleInput), (ReferenceInput, editor.ReferenceInput) })
        {
            box.Text = input.Text;
            box.TextChanged += (_, _) => input.Text = box.Text ?? "";
        }
        CancelButton.Click += (_, _) => Finish(false);
        CreateButton.Click += (_, _) => Finish(true);
        KeyDown += (_, e) =>
        {
            if (e.Handled || e.KeyModifiers != KeyModifiers.None) return;
            if (e.Key == Key.Escape) { e.Handled = true; Finish(false); }
            else if (e.Key == Key.Enter && e.Source is TextBox) { e.Handled = true; Finish(true); }
        };
        host.Content = this;
        host.IsVisible = true;
        Dispatcher.UIThread.Post(() => TitleInput.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        return completion.Task;

        void Finish(bool accepted)
        {
            if (completion.Task.IsCompleted) return;
            host.IsVisible = false;
            host.Content = null;
            if (previous?.IsEffectivelyVisible == true) previous.Focus();
            completion.TrySetResult(accepted);
        }
    }
}
