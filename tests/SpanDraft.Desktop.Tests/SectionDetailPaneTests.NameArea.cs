using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-98 A2 and A3: field, reset and apply of the name edit are one interaction area, fully usable by keyboard and mouse, and
/// Escape means the same in library and project. The tests drive real focus changes, key events and clicks; running a command
/// alone proves nothing about the keyboard.
/// </summary>
public sealed partial class SectionDetailPaneTests
{
    private static Control? FocusedControl(Page page) => TopLevel.GetTopLevel(page.View)?.FocusManager?.GetFocusedElement() as Control;

    private static void Settle(Page page) { Dispatcher.UIThread.RunJobs(); page.Layout(); }

    /// <summary>A key goes to the focused element and bubbles as in the application; Tab is handled by the window's navigation.</summary>
    private static void KeyOnFocused(Page page, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var target = FocusedControl(page) ?? page.View;
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = target });
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key, KeyModifiers = modifiers, Source = target });
        Settle(page);
    }

    private static void TypeOnFocused(Page page, string text)
    {
        foreach (char c in text)
        {
            (FocusedControl(page) ?? page.View).RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = c.ToString() });
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>A mouse click on a button: the press moves the focus there, the click follows.</summary>
    private static void ClickWithMouse(Page page, Button button)
    {
        Assert.True(button.IsEffectivelyVisible);
        button.Focus(NavigationMethod.Pointer);
        Settle(page);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(page);
    }

    private static async Task<Page> EditingLibrary(bool automatic, Dialogs? dialogs = null)
    {
        var page = await Library(automatic, dialogs: dialogs);
        page.Library.EditCommand.Execute(null);
        page.Layout();
        return page;
    }

    /// <summary>Opens the name edit with the keyboard: the pencil has the focus and Enter activates it.</summary>
    private static TextBox OpenNameByKeyboard(Page page)
    {
        var pencil = page.Part<Button>("EditNameButton");
        Assert.True(pencil.Focus(NavigationMethod.Tab));
        KeyOnFocused(page, Key.Enter);
        var box = page.Part<TextBox>("NameBox");
        Assert.True(box.IsEffectivelyVisible);
        return box;
    }

    private static TextBox FirstGeometryField(Page page) =>
        page.View.GetVisualDescendants().OfType<TextBox>().First(c => c.IsEffectivelyVisible && c.DataContext is SectionDefinitionInput);

    // ---- A2: keyboard --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ThePencilActivatedByKeyboardFocusesTheNameFieldWithTheWholeTextSelected()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await EditingLibrary(automatic: true);
        var box = OpenNameByKeyboard(page);
        Assert.True(page.Library.Editor!.IsEditingName);
        Assert.Same(box, FocusedControl(page));
        Assert.Equal(0, Math.Min(box.SelectionStart, box.SelectionEnd));
        Assert.Equal(box.Text!.Length, Math.Abs(box.SelectionEnd - box.SelectionStart));
        page.Close();
    }

    [Fact]
    public async Task TabAndShiftTabMoveBetweenFieldResetAndApplyWithoutEndingTheEditOrChangingTheName()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await EditingLibrary(automatic: false);
        var editor = page.Library.Editor!;
        var box = OpenNameByKeyboard(page);
        TypeOnFocused(page, "Träger A");
        string typed = box.Text!;
        Assert.Equal("Träger A", typed);

        KeyOnFocused(page, Key.Tab);
        Assert.Same(page.Part<Button>("ResetNameButton"), FocusedControl(page));
        Assert.True(editor.IsEditingName); Assert.Equal("Träger A", editor.PendingName);
        KeyOnFocused(page, Key.Tab);
        Assert.Same(page.Part<Button>("ApplyNameButton"), FocusedControl(page));
        Assert.True(editor.IsEditingName); Assert.Equal("Träger A", editor.PendingName);
        KeyOnFocused(page, Key.Tab, KeyModifiers.Shift);
        Assert.Same(page.Part<Button>("ResetNameButton"), FocusedControl(page));
        KeyOnFocused(page, Key.Tab, KeyModifiers.Shift);
        Assert.Same(box, FocusedControl(page));
        Assert.True(editor.IsEditingName);
        // Nothing was lost on the way: the typed text is the field's text and the pending name.
        Assert.Equal(typed, box.Text); Assert.Equal(typed, editor.PendingName);
        page.Close();
    }

    [Fact]
    public async Task EnterInTheFieldConfirmsAndTheFocusReturnsToThePencil()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await EditingLibrary(automatic: true);
        var editor = page.Library.Editor!;
        var box = OpenNameByKeyboard(page);
        TypeOnFocused(page, "Mein Name");
        KeyOnFocused(page, Key.Enter);
        Assert.False(editor.IsEditingName);
        Assert.Equal("Mein Name", editor.DisplayName); Assert.True(editor.HasCustomName);
        Assert.Same(page.Part<Button>("EditNameButton"), FocusedControl(page));
        page.Close();
    }

    [Fact]
    public async Task ResetActivatedByKeyboardRestoresTheAutomaticNameAndTheFocusReturnsToThePencil()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await EditingLibrary(automatic: false);
        var editor = page.Library.Editor!;
        Assert.True(editor.HasCustomName);
        OpenNameByKeyboard(page);
        KeyOnFocused(page, Key.Tab);
        Assert.Same(page.Part<Button>("ResetNameButton"), FocusedControl(page));
        KeyOnFocused(page, Key.Enter);
        Assert.False(editor.IsEditingName);
        Assert.False(editor.HasCustomName);
        Assert.Equal(editor.TechnicalName, editor.DisplayName);
        Assert.Same(page.Part<Button>("EditNameButton"), FocusedControl(page));
        page.Close();
    }

    [Fact]
    public async Task ApplyActivatedByKeyboardConfirmsTheTypedNameAndTheFocusReturnsToThePencil()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await EditingLibrary(automatic: true);
        var editor = page.Library.Editor!;
        OpenNameByKeyboard(page);
        TypeOnFocused(page, "Per Tastatur");
        KeyOnFocused(page, Key.Tab); KeyOnFocused(page, Key.Tab);
        Assert.Same(page.Part<Button>("ApplyNameButton"), FocusedControl(page));
        Assert.True(editor.IsEditingName);
        KeyOnFocused(page, Key.Enter);
        Assert.False(editor.IsEditingName);
        Assert.Equal("Per Tastatur", editor.DisplayName); Assert.True(editor.HasCustomName);
        Assert.Same(page.Part<Button>("EditNameButton"), FocusedControl(page));
        page.Close();
    }

    [Fact]
    public async Task AMouseClickOnResetOrApplyDoesNotCommitBeforeTheClickAndThenActsOnce()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await EditingLibrary(automatic: true);
        var editor = page.Library.Editor!;
        string automatic = editor.DisplayName;
        OpenNameByKeyboard(page);
        TypeOnFocused(page, "Mit der Maus");

        // The press moves the focus to the button: the edit goes on and nothing is taken over yet.
        var apply = page.Part<Button>("ApplyNameButton");
        apply.Focus(NavigationMethod.Pointer); Settle(page);
        Assert.True(editor.IsEditingName); Assert.False(editor.HasCustomName); Assert.Equal(automatic, editor.DisplayName);
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(page);
        Assert.False(editor.IsEditingName);
        Assert.Equal("Mit der Maus", editor.DisplayName);
        Assert.True(editor.CanUndo);
        Assert.True(editor.Undo());
        Assert.Equal(automatic, editor.DisplayName);   // one history step, not two

        page.Part<Button>("EditNameButton").Command!.Execute(null); Settle(page);
        ClickWithMouse(page, page.Part<Button>("ResetNameButton"));
        Assert.False(editor.IsEditingName); Assert.False(editor.HasCustomName);
        page.Close();
    }

    [Fact]
    public async Task LeavingTheNameAreaToAnotherFieldCommitsAndNeverPullsTheFocusBack()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await EditingLibrary(automatic: true);
        var editor = page.Library.Editor!;
        OpenNameByKeyboard(page);
        TypeOnFocused(page, "Verlassen");
        // Through the reset button first (inside the area), then to a dimension field.
        KeyOnFocused(page, Key.Tab);
        Assert.True(editor.IsEditingName);
        var field = FirstGeometryField(page);
        Assert.True(field.Focus(NavigationMethod.Pointer));
        Settle(page);
        Assert.False(editor.IsEditingName);
        Assert.Equal("Verlassen", editor.DisplayName); Assert.True(editor.HasCustomName);
        Assert.Same(field, FocusedControl(page));
        page.Close();
    }

    [Fact]
    public async Task AnEmptyOrInvalidNameStaysCorrectableThroughEnterApplyAndTabNavigation()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await EditingLibrary(automatic: false);
        var editor = page.Library.Editor!;
        var box = OpenNameByKeyboard(page);
        box.Text = "   ";
        KeyOnFocused(page, Key.Enter);
        Assert.True(editor.IsEditingName); Assert.True(editor.HasNameError);
        Assert.Same(box, FocusedControl(page));

        // Apply by keyboard with the empty name: refused, the edit stays and the field takes the focus back to correct it.
        KeyOnFocused(page, Key.Tab); KeyOnFocused(page, Key.Tab);
        Assert.Same(page.Part<Button>("ApplyNameButton"), FocusedControl(page));
        KeyOnFocused(page, Key.Enter);
        Assert.True(editor.IsEditingName); Assert.True(editor.HasNameError);
        Assert.Same(box, FocusedControl(page));
        // Moving around the area does not turn the refusal into a commit.
        KeyOnFocused(page, Key.Tab);
        Assert.True(editor.IsEditingName);

        box.Focus(NavigationMethod.Tab);
        box.Text = "Korrigiert";
        Assert.False(editor.HasNameError);
        KeyOnFocused(page, Key.Enter);
        Assert.False(editor.IsEditingName); Assert.Equal("Korrigiert", editor.DisplayName);
        page.Close();
    }

    [Fact]
    public async Task TheDeferredFocusRequestOfAnEndedNameEditNeverTakesTheFocusAway()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await EditingLibrary(automatic: true);
        var editor = page.Library.Editor!;
        // The pencil queues the focus request for the field; the edit ends and the focus goes elsewhere before it runs.
        page.Part<Button>("EditNameButton").Command!.Execute(null);
        editor.CancelNameEdit();
        var field = FirstGeometryField(page);
        Assert.True(field.Focus(NavigationMethod.Pointer));
        Dispatcher.UIThread.RunJobs();
        Assert.Same(field, FocusedControl(page));
        Assert.False(editor.IsEditingName);

        page.Close();
    }

    // ---- A3: Escape ----------------------------------------------------------------------------------------------------------

    private static async Task<(Page Page, Dialogs Dialogs)> LibraryEdit()
    {
        var dialogs = new Dialogs { DiscardDraft = false };
        var page = await EditingLibrary(automatic: true, dialogs);
        return (page, dialogs);
    }

    private static async Task<(Page Page, SectionDefinitionViewModel Editor)> ProjectEdit()
    {
        var main = await Workspace();
        main.NewCommand.Execute(null);
        main.Setup.ShowSections();
        var editor = main.Setup.Definition!;
        var page = Show(main, editor.Host!);
        editor.SelectForm(SectionEditorType.Circle);
        Fill(editor);
        page.Layout();
        return (page, editor);
    }

    [Fact]
    public async Task EscapeInTheLibraryCancelsOnlyAnInvalidNameEditWhileADimensionFieldHasTheFocus()
    {
        using var environment = new DesktopControlEnvironment();
        var (page, dialogs) = await LibraryEdit();
        var editor = page.Library.Editor!;
        var box = OpenNameByKeyboard(page);
        box.Text = "";
        // The invalid edit is open; a dimension field has the focus (the reproduction of the finding).
        KeyOnFocused(page, Key.Enter);
        Assert.True(editor.IsEditingName);
        var field = FirstGeometryField(page);
        Assert.True(field.Focus(NavigationMethod.Pointer));
        Settle(page);
        Assert.True(editor.IsEditingName, "the empty name keeps the edit open when the focus leaves");

        KeyOnFocused(page, Key.Escape);
        Assert.False(editor.IsEditingName);
        Assert.Same(editor, page.Library.Editor);
        Assert.Same(page.Library, page.Main.CurrentViewModel);
        Assert.Empty(dialogs.DraftQuestions); Assert.Equal(0, dialogs.LeaveQuestions);
        // The focus was outside the area and stays there.
        Assert.Same(field, FocusedControl(page));
        page.Close();
    }

    [Theory]
    [InlineData("NameBox")]
    [InlineData("ResetNameButton")]
    [InlineData("ApplyNameButton")]
    public async Task EscapeOnAnyMemberOfTheNameAreaCancelsOnlyTheNameEditAndTheFocusGoesToThePencil(string member)
    {
        using var environment = new DesktopControlEnvironment();
        var (page, _) = await LibraryEdit();
        var editor = page.Library.Editor!;
        string before = editor.DisplayName;
        OpenNameByKeyboard(page);
        TypeOnFocused(page, "Verworfen");
        page.Part<Control>(member).Focus(NavigationMethod.Tab);
        Settle(page);
        Assert.True(editor.IsEditingName);

        KeyOnFocused(page, Key.Escape);
        Assert.False(editor.IsEditingName);
        Assert.Equal(before, editor.DisplayName); Assert.False(editor.HasCustomName);
        Assert.Same(editor, page.Library.Editor);
        Assert.Same(page.Part<Button>("EditNameButton"), FocusedControl(page));
        page.Close();
    }

    [Fact]
    public async Task EscapeAfterTheNameEditEndedLeavesTheLibraryEditAsBefore()
    {
        using var environment = new DesktopControlEnvironment();
        var (page, dialogs) = await LibraryEdit();
        OpenNameByKeyboard(page);
        KeyOnFocused(page, Key.Escape);
        Assert.False(page.Library.Editor!.IsEditingName);
        // No name edit and no change: the existing context behavior (back) applies, once.
        var field = FirstGeometryField(page);
        field.Focus(NavigationMethod.Pointer);
        KeyOnFocused(page, Key.Escape);
        // Nothing was changed, so leaving needs no question and the session is closed.
        Assert.Null(page.Library.Editor);
        Assert.Empty(dialogs.DraftQuestions);
        page.Close();
    }

    [Fact]
    public async Task EscapeWithTheFormSelectorOpenClosesOnlyTheDropdown()
    {
        using var environment = new DesktopControlEnvironment();
        var (page, _) = await LibraryEdit();
        var editor = page.Library.Editor!;
        var selector = page.View.GetVisualDescendants().OfType<ComboBox>().Single(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == Strings.SectionFormLabel);
        Assert.True(selector.Focus(NavigationMethod.Tab));
        selector.IsDropDownOpen = true;
        Settle(page);
        Assert.True(selector.IsDropDownOpen);
        KeyOnFocused(page, Key.Escape);
        Assert.False(selector.IsDropDownOpen);
        Assert.Same(editor, page.Library.Editor);
        Assert.Same(page.Library, page.Main.CurrentViewModel);
        page.Close();
    }

    [Fact]
    public async Task EscapeInTheProjectEditorCancelsTheNameEditFirstFromAnyFocusAndThenTheDefinitionOnce()
    {
        using var environment = new DesktopControlEnvironment();
        var (page, editor) = await ProjectEdit();
        int closed = 0;
        editor.CloseRequested += _ => closed++;
        var box = OpenNameByKeyboard(page);
        box.Text = "Projektname";
        KeyOnFocused(page, Key.Enter);               // a valid name confirms ...
        Assert.False(editor.IsEditingName);
        page.Part<Button>("EditNameButton").Command!.Execute(null); Settle(page);
        page.Part<TextBox>("NameBox").Text = "";
        var field = FirstGeometryField(page);
        field.Focus(NavigationMethod.Pointer); Settle(page);
        Assert.True(editor.IsEditingName);           // ... an empty one stays open while the focus is elsewhere

        KeyOnFocused(page, Key.Escape);
        Assert.False(editor.IsEditingName);
        Assert.Equal(0, closed);
        Assert.Same(field, FocusedControl(page));

        KeyOnFocused(page, Key.Escape);
        Assert.Equal(1, closed);                     // one Escape, one cancellation
        page.Close();
    }

    [Fact]
    public async Task EscapeOnResetOrApplyInTheProjectEditorCancelsOnlyTheNameEdit()
    {
        using var environment = new DesktopControlEnvironment();
        foreach (var member in new[] { "ResetNameButton", "ApplyNameButton" })
        {
            var (page, editor) = await ProjectEdit();
            int closed = 0;
            editor.CloseRequested += _ => closed++;
            OpenNameByKeyboard(page);
            page.Part<Control>(member).Focus(NavigationMethod.Tab);
            Settle(page);
            KeyOnFocused(page, Key.Escape);
            Assert.False(editor.IsEditingName);
            Assert.Equal(0, closed);
            Assert.Same(page.Part<Button>("EditNameButton"), FocusedControl(page));
            page.Close();
        }
    }

    [Theory]
    [InlineData(1300, 800)]
    [InlineData(1100, 650)]
    public async Task ALongNameKeepsTheShownControlsOfTheProjectEditorInsideThePane(int width, int height)
    {
        using var environment = new DesktopControlEnvironment();
        var (page, editor) = await ProjectEdit();
        editor.BeginNameEdit(); editor.PendingName = new string('W', 160); Assert.True(editor.CommitName());
        ArrangeSection(page.Window, width, height);

        // The project editor has pencil and "save to library" but no favorite and no management actions.
        var title = Visible(page, "DetailTitle"); var pencil = Visible(page, "EditNameButton"); var save = Visible(page, "SaveLibraryButton");
        Assert.NotNull(title); Assert.NotNull(pencil); Assert.NotNull(save);
        Assert.Null(Visible(page, "DetailStar")); Assert.Null(Visible(page, "DeleteAction")); Assert.Null(Visible(page, "EditAction"));
        var pane = page.At(page.Pane);
        AssertInside(page, pane, title!, "title"); AssertInside(page, pane, pencil!, "pencil"); AssertInside(page, pane, save!, "save to library");
        AssertSideBySide(page, title!, pencil!);
        Assert.Equal(new string('W', 160), ToolTip.GetTip(title!));

        editor.BeginNameEdit();
        ArrangeSection(page.Window, width, height);
        var box = Visible(page, "NameBox"); var reset = Visible(page, "ResetNameButton"); var apply = Visible(page, "ApplyNameButton");
        Assert.NotNull(box); Assert.NotNull(reset); Assert.NotNull(apply);
        Assert.Null(Visible(page, "DetailTitle")); Assert.Null(Visible(page, "EditNameButton"));
        AssertInside(page, pane, box!, "name field"); AssertInside(page, pane, reset!, "reset"); AssertInside(page, pane, apply!, "apply");
        AssertSideBySide(page, box!, reset!, apply!);
        page.Close();
    }
}
