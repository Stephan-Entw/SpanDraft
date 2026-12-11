using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// The note input of the four entity flyouts: last field before the footer, multiline, contained in the flyout, Enter
/// adds a line break instead of confirming, Escape cancels and OK commits the note.
/// </summary>
[Collection("Avalonia")]
public sealed class DesktopEntityNoteControlTests
{
    public enum Kind { Support, Force, Distributed, Release }

    public static TheoryData<string, Kind> Cases()
    {
        var data = new TheoryData<string, Kind>();
        foreach (var culture in new[] { "de-DE", "en-US" })
            foreach (var kind in Enum.GetValues<Kind>()) data.Add(culture, kind);
        return data;
    }

    private static Length M(double meters) => Length.FromMeters(meters);

    /// <summary>Creates the entity with a note, opens its edit draft and returns its id and flyout.</summary>
    private static (Guid Id, Control Flyout) Existing(EditorViewModel editor, Kind kind, string note)
    {
        switch (kind)
        {
            case Kind.Support:
                editor.ToggleSupportTool(SupportType.Pinned); editor.HoverPlacement(M(.3)); Assert.True(editor.PlaceSupport());
                editor.SupportDraft!.NoteText = note; Assert.True(editor.ConfirmSupport());
                var support = editor.Document.Supports[^1].Id; Assert.True(editor.EditSupport(support));
                return (support, new SupportFlyout { DataContext = editor });
            case Kind.Force:
                editor.ToggleLoadTool(PointLoadKind.Force); editor.HoverLoadPlacement(M(.4)); Assert.True(editor.PlaceLoad());
                editor.LoadDraft!.NoteText = note; Assert.True(editor.ConfirmLoad());
                var load = editor.Document.Loads[^1].Id; Assert.True(editor.EditLoad(load));
                return (load, new PointLoadFlyout { DataContext = editor });
            case Kind.Distributed:
                editor.ToggleDistributedLoadTool();
                editor.HoverDistributedLoadPlacement(M(.2)); Assert.True(editor.PlaceDistributedLoadEndpoint());
                editor.HoverDistributedLoadPlacement(M(.8)); Assert.True(editor.PlaceDistributedLoadEndpoint());
                editor.DistributedLoadDraft!.NoteText = note; Assert.True(editor.ConfirmDistributedLoad());
                var distributed = editor.Document.DistributedLoads[^1].Id; Assert.True(editor.EditDistributedLoad(distributed));
                return (distributed, new DistributedLoadFlyout { DataContext = editor });
            default:
                editor.ToggleMomentReleaseTool(); editor.HoverMomentReleasePlacement(M(.5)); Assert.True(editor.PlaceMomentRelease());
                editor.MomentReleaseDraft!.NoteText = note; Assert.True(editor.ConfirmMomentRelease());
                var release = editor.Document.MomentReleases[^1].Id; Assert.True(editor.EditMomentRelease(release));
                return (release, new MomentReleaseFlyout { DataContext = editor });
        }
    }

    private static string? Note(EditorViewModel editor, Guid id) => editor.Document.Supports.FirstOrDefault(s => s.Id == id)?.Note
        ?? editor.Document.Loads.FirstOrDefault(l => l.Id == id)?.Note
        ?? editor.Document.DistributedLoads.FirstOrDefault(l => l.Id == id)?.Note
        ?? editor.Document.MomentReleases.Single(r => r.Id == id).Note;

    private static bool HasDraft(EditorViewModel editor) => editor.SupportDraft is not null || editor.LoadDraft is not null
        || editor.DistributedLoadDraft is not null || editor.MomentReleaseDraft is not null;

    private static Window Open(Control flyout, double width = 360, double height = 700)
    {
        var window = new Window { Content = flyout, Width = width, Height = height, SizeToContent = SizeToContent.Manual };
        window.Show(); window.Measure(new Size(width, height)); window.Arrange(new Rect(0, 0, width, height));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Size(window.Width, window.Height)); window.Arrange(new Rect(0, 0, window.Width, window.Height));
        Dispatcher.UIThread.RunJobs();
    }

    private static void Key(Control target, Key key) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = target });

    [Theory, MemberData(nameof(Cases))]
    public void TheNoteIsTheLastFieldBeforeTheFooterAndShowsTheStoredNote(string culture, Kind kind)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var editor = new EditorViewModel(DesktopLayoutFixture.Document(), () => { });
        var (_, flyout) = Existing(editor, kind, "stored");
        var window = Open(flyout);
        var note = flyout.FindControl<TextBox>("NoteInput")!;
        var footer = flyout.FindControl<StackPanel>("Footer")!;
        Assert.Equal("stored", note.Text);
        Assert.True(note.AcceptsReturn);
        Assert.Equal(TextWrapping.Wrap, note.TextWrapping);
        Assert.Equal(Strings.EntityNoteLabel, Avalonia.Automation.AutomationProperties.GetName(note));
        Assert.Equal(culture == "de-DE" ? "Notiz (optional)" : "Note (optional)", Strings.EntityNoteLabel);
        // The note is the last input: below every other text box, directly above the footer.
        var inputs = flyout.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).ToArray();
        double noteTop = note.TranslatePoint(default, flyout)!.Value.Y;
        Assert.All(inputs.Where(t => t != note), t => Assert.True(t.TranslatePoint(default, flyout)!.Value.Y < noteTop));
        Assert.True(noteTop + note.Bounds.Height <= footer.TranslatePoint(default, flyout)!.Value.Y);
        // It spans the form: the same left edge as the labels and the right edge of the widest row.
        var formRight = flyout.GetVisualDescendants().OfType<FlyoutFormRow>().Where(r => r.IsEffectivelyVisible)
            .Max(r => r.TranslatePoint(new Point(r.Bounds.Width, 0), flyout)!.Value.X);
        Assert.Equal(formRight, note.TranslatePoint(new Point(note.Bounds.Width, 0), flyout)!.Value.X, 1.0);
        window.Close();
    }

    [Theory, MemberData(nameof(Cases))]
    public void EnterInTheNoteAddsALineAndOkCommitsIt(string culture, Kind kind)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var editor = new EditorViewModel(DesktopLayoutFixture.Document(), () => { });
        var (id, flyout) = Existing(editor, kind, "old");
        var window = Open(flyout);
        var note = flyout.FindControl<TextBox>("NoteInput")!;
        note.Focus(); note.Text = "first"; note.CaretIndex = note.Text.Length;
        Key(note, Avalonia.Input.Key.Enter);
        Dispatcher.UIThread.RunJobs();
        // Enter stays in the note: the draft is still open and the note has a second line.
        Assert.True(HasDraft(editor));
        Assert.Contains("\n", note.Text!.Replace("\r\n", "\n"));
        note.Text = "first\nsecond";
        Assert.Equal("old", Note(editor, id));
        var ok = flyout.FindControl<Button>("ConfirmAction")!;
        Assert.True(ok.IsEffectivelyEnabled);
        ok.Command!.Execute(ok.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.False(HasDraft(editor));
        Assert.Equal("first\nsecond", Note(editor, id));
        window.Close();
    }

    [Theory, MemberData(nameof(Cases))]
    public void EnterInAnotherFieldStillConfirms(string culture, Kind kind)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var editor = new EditorViewModel(DesktopLayoutFixture.Document(), () => { });
        var (id, flyout) = Existing(editor, kind, "old");
        var window = Open(flyout);
        flyout.FindControl<TextBox>("NoteInput")!.Text = "new";
        var name = flyout.FindControl<TextBox>("NameInput")!;
        name.Focus();
        Key(name, Avalonia.Input.Key.Enter);
        Dispatcher.UIThread.RunJobs();
        Assert.False(HasDraft(editor));
        Assert.Equal("new", Note(editor, id));
        window.Close();
    }

    [Theory, MemberData(nameof(Cases))]
    public void EscapeInTheNoteCancelsTheDraft(string culture, Kind kind)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var editor = new EditorViewModel(DesktopLayoutFixture.Document(), () => { });
        var (id, flyout) = Existing(editor, kind, "old");
        var window = Open(flyout);
        var note = flyout.FindControl<TextBox>("NoteInput")!;
        note.Focus(); note.Text = "discarded";
        Key(note, Avalonia.Input.Key.Escape);
        Dispatcher.UIThread.RunJobs();
        Assert.False(HasDraft(editor));
        Assert.Equal("old", Note(editor, id));
        window.Close();
    }

    [Theory, MemberData(nameof(Cases))]
    public void ALongNoteStaysInsideTheFlyoutAndScrollsVertically(string culture, Kind kind)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var editor = new EditorViewModel(DesktopLayoutFixture.Document(), () => { });
        var (_, flyout) = Existing(editor, kind, "short");
        // An unconstrained host, like the popup: the flyout takes its natural width.
        var window = new Window { Content = flyout, SizeToContent = SizeToContent.WidthAndHeight };
        window.Show(); Dispatcher.UIThread.RunJobs();
        var note = flyout.FindControl<TextBox>("NoteInput")!;
        double width = flyout.Bounds.Width, height = note.Bounds.Height;
        note.Text = string.Join(" ", Enumerable.Repeat("Unterzug-Auflagerdetail", 40))
            + "\n" + new string('W', 300) + "\n" + string.Join("\n", Enumerable.Range(1, 20));
        Dispatcher.UIThread.RunJobs();
        // Long words or many lines never widen the flyout or grow the box; the text wraps and scrolls inside it.
        Assert.Equal(width, flyout.Bounds.Width, 0.5);
        Assert.Equal(height, note.Bounds.Height, 0.5);
        Assert.True(note.Bounds.Height >= 2 * note.FontSize * 1.2, "about three lines");
        var scroll = note.GetVisualDescendants().OfType<ScrollViewer>().Single();
        Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        Assert.Equal(scroll.Viewport.Width, scroll.Extent.Width, 0.5);
        var footer = flyout.FindControl<StackPanel>("Footer")!;
        Assert.True(footer.TranslatePoint(new Point(0, footer.Bounds.Height), flyout)!.Value.Y <= flyout.Bounds.Height + 0.5);
        window.Close();
    }
}
