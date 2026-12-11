using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Units;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The native compatibility dialog for names that are reserved for self-weight.</summary>
[Collection("Avalonia")]
public sealed class DesktopReservedEntityNamesWindowTests
{
    private static EditorDocument Conflicting(int count) => SelfWeightTestProjects.Document().WithLoads(
        Enumerable.Range(1, count).Select(i => (EditorPointLoad)new EditorPointForce(Guid.NewGuid(), M(i * 2.0 / (count + 1)),
            Force.FromNewtons(-100), "g" + i.ToString(CultureInfo.InvariantCulture))));

    private static ReservedEntityNamesViewModel Model(int count)
    {
        var document = Conflicting(count);
        return new(
            document,
            ReservedEntityNameResolution.FindConflicts(document),
            ResultPresentationOptions.Default,
            ReservedNameResolutionContext.Open);
    }

    private static void Arrange(Window window)
    {
        window.ApplyTemplate();
        for (int i = 0; i < 3; i++)
        {
            window.Measure(new Size(window.Width, 900)); window.Arrange(new Rect(0, 0, window.Width, 900));
            ((Control)window.Content!).InvalidateMeasure(); ((Control)window.Content!).InvalidateArrange();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static (Window Owner, ReservedEntityNamesWindow Dialog, Task<IReadOnlyDictionary<Guid, string>?> Answer) Open(
        ReservedEntityNamesViewModel model)
    {
        var owner = new Window { Width = 1100, Height = 650 }; owner.Show();
        var answer = new ProjectDialogs(owner).ResolveReservedEntityNamesAsync(model);
        Dispatcher.UIThread.RunJobs();
        var dialog = owner.OwnedWindows.OfType<ReservedEntityNamesWindow>().Single();
        Arrange(dialog);
        return (owner, dialog, answer);
    }

    private static TextBox[] Inputs(Window dialog) => dialog.GetVisualDescendants().OfType<TextBox>().ToArray();

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public async Task RowsArePrefilledAndContainedAndConfirmReturnsTheMapping(string culture)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new(culture);
        using var environment = new DesktopControlEnvironment();
        var model = Model(2);
        var (owner, dialog, answer) = Open(model);
        try
        {
            var inputs = Inputs(dialog);
            Assert.Equal(model.Rows.Select(r => r.Conflict.Suggestion), inputs.Select(t => t.Text));
            Assert.Equal(dialog, TopLevel.GetTopLevel(inputs[0]));
            foreach (var text in dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible))
                Assert.True(text.TranslatePoint(new(text.Bounds.Width, 0), dialog)!.Value.X <= dialog.Width + 0.5, text.Text);
            var confirm = dialog.FindControl<Button>("ConfirmReservedNamesButton")!;
            Assert.Equal(culture == "de-DE" ? "Umbenennen und öffnen" : "Rename and open", confirm.Content);
            confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs();
            Assert.True(answer.IsCompleted);
            Assert.Equal(model.Rows.ToDictionary(r => r.Id, r => r.Replacement), await answer);
        }
        finally { foreach (var window in owner.OwnedWindows.ToArray()) window.Close(); owner.Close(); CultureInfo.CurrentUICulture = previous; }
    }

    [Fact]
    public async Task InvalidNamesShowFeedbackAndDisableConfirmation()
    {
        using var environment = new DesktopControlEnvironment();
        var model = Model(2);
        var (owner, dialog, answer) = Open(model);
        try
        {
            Inputs(dialog)[1].Text = Inputs(dialog)[0].Text!.ToLowerInvariant();
            Dispatcher.UIThread.RunJobs();
            var confirm = dialog.FindControl<Button>("ConfirmReservedNamesButton")!;
            Assert.False(confirm.IsEffectivelyEnabled);
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == Strings.DuplicateEntityName);
            dialog.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Dispatcher.UIThread.RunJobs();
            Assert.False(answer.IsCompleted);
            dialog.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Dispatcher.UIThread.RunJobs();
            Assert.True(answer.IsCompleted); Assert.Null(await answer);
        }
        finally { foreach (var window in owner.OwnedWindows.ToArray()) window.Close(); owner.Close(); }
    }

    [Fact]
    public async Task TheTitleBarButtonCancelsAndManyRowsScrollAboveAVisibleFooter()
    {
        using var environment = new DesktopControlEnvironment();
        var (owner, dialog, answer) = Open(Model(12));
        try
        {
            var scroller = dialog.FindControl<ScrollViewer>("ConflictScroller")!;
            Assert.True(scroller.Bounds.Height <= 320.5);
            Assert.True(scroller.Extent.Height > scroller.Viewport.Height);
            var confirm = dialog.FindControl<Button>("ConfirmReservedNamesButton")!;
            Assert.True(confirm.IsEffectivelyVisible);
            Assert.True(confirm.TranslatePoint(new(0, confirm.Bounds.Height), dialog)!.Value.Y <= dialog.Bounds.Height + 0.5);
            dialog.Close(); Dispatcher.UIThread.RunJobs();
            Assert.True(answer.IsCompleted); Assert.Null(await answer);
        }
        finally { foreach (var window in owner.OwnedWindows.ToArray()) window.Close(); owner.Close(); }
    }
}
