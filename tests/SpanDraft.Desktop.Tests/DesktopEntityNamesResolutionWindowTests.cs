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
public sealed class DesktopEntityNamesResolutionWindowTests
{
    private static EditorDocument Conflicting(int count) => SelfWeightTestProjects.Document().WithLoads(
        Enumerable.Range(1, count).Select(i => (EditorPointLoad)new EditorPointForce(Guid.NewGuid(), M(i * 2.0 / (count + 1)),
            Force.FromNewtons(-100), "g" + i.ToString(CultureInfo.InvariantCulture))));

    private static EntityNamesResolutionViewModel Model(int count)
    {
        var document = Conflicting(count);
        return new(
            document,
            EntityNameResolution.FindConflicts(document),
            ResultPresentationOptions.Default,
            EntityNameResolutionContext.Open);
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

    private static (Window Owner, EntityNamesResolutionWindow Dialog, Task<IReadOnlyDictionary<Guid, string>?> Answer) Open(
        EntityNamesResolutionViewModel model)
    {
        var owner = new Window { Width = 1100, Height = 650 }; owner.Show();
        var answer = new ProjectDialogs(owner).ResolveEntityNamesAsync(model);
        Dispatcher.UIThread.RunJobs();
        var dialog = owner.OwnedWindows.OfType<EntityNamesResolutionWindow>().Single();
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
            var confirm = dialog.FindControl<Button>("ConfirmNameResolutionButton")!;
            Assert.Equal(culture == "de-DE" ? "Aktualisieren und öffnen" : "Update and open", confirm.Content);
            confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs();
            Assert.True(answer.IsCompleted);
            Assert.Equal(model.Rows.ToDictionary(r => r.Id, r => r.Replacement), await answer);
        }
        finally { foreach (var window in owner.OwnedWindows.ToArray()) window.Close(); owner.Close(); CultureInfo.CurrentUICulture = previous; }
    }

    [Fact]
    public async Task ALongIdentifierWrapsAndShowsItsReasonAndTheNoteTransfer()
    {
        using var environment = new DesktopControlEnvironment();
        string longName = string.Concat(Enumerable.Repeat("Maschinenlager Typ XY ", 12)).Trim();
        var document = SelfWeightTestProjects.Document().WithLoads([
            new EditorPointForce(Guid.NewGuid(), M(1), Force.FromNewtons(-100), longName),
            new EditorPointForce(Guid.NewGuid(), M(2), Force.FromNewtons(-100), "g1")]);
        var model = new EntityNamesResolutionViewModel(document, EntityNameResolution.FindConflicts(document),
            ResultPresentationOptions.Default, EntityNameResolutionContext.Restore);
        var (owner, dialog, answer) = Open(model);
        try
        {
            Assert.Equal(520, dialog.Bounds.Width, 0.5);
            var visible = dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToArray();
            var heading = visible.Single(t => t.Text!.StartsWith(longName, StringComparison.Ordinal));
            Assert.True(heading.Bounds.Height > heading.FontSize * 2, "The long identifier wraps.");
            foreach (var text in visible)
                Assert.True(text.TranslatePoint(new(text.Bounds.Width, 0), dialog)!.Value.X <= dialog.Width + 0.5, text.Text);
            Assert.Single(visible, t => t.Text == Strings.EntityNamesNoteTransfer);
            Assert.Single(visible, t => t.Text == Strings.EntityNamesReasonTooLong);
            Assert.Single(visible, t => t.Text == Strings.EntityNamesReasonReserved);
            Assert.Equal(Strings.EntityNamesUpdateAndRestore,
                dialog.FindControl<Button>("ConfirmNameResolutionButton")!.Content);
            Assert.Equal(2, Inputs(dialog).Length); // No editable note field: notes are edited later in the entity flyout.
            dialog.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Dispatcher.UIThread.RunJobs();
            Assert.Null(await answer);
        }
        finally { foreach (var window in owner.OwnedWindows.ToArray()) window.Close(); owner.Close(); }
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
            var confirm = dialog.FindControl<Button>("ConfirmNameResolutionButton")!;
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
            var confirm = dialog.FindControl<Button>("ConfirmNameResolutionButton")!;
            Assert.True(confirm.IsEffectivelyVisible);
            Assert.True(confirm.TranslatePoint(new(0, confirm.Bounds.Height), dialog)!.Value.Y <= dialog.Bounds.Height + 0.5);
            dialog.Close(); Dispatcher.UIThread.RunJobs();
            Assert.True(answer.IsCompleted); Assert.Null(await answer);
        }
        finally { foreach (var window in owner.OwnedWindows.ToArray()) window.Close(); owner.Close(); }
    }
}
