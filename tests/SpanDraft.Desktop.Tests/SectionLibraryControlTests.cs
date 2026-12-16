using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The section library page as a control: deleting, saving from a project definition and reachability.</summary>
[Collection("Avalonia")]
public sealed class SectionLibraryControlTests : SectionDefinitionRedesignTestSupport
{
    private sealed record Page(MainWindowViewModel Main, SectionLibraryViewModel Library, SectionLibraryView View, Window Window,
        Files Files, Dialogs Dialogs, int Width, int Height)
    {
        public T Part<T>(string name) where T : Control => Assert.Single(View.GetVisualDescendants().OfType<T>(), c => c.Name == name);
        public void Layout() => ArrangeSection(Window, Width, Height);
        public Rect At(Control control) => new(control.TranslatePoint(default, View)!.Value, control.Bounds.Size);
        public Button DeleteButton => Assert.Single(View.GetVisualDescendants().OfType<Button>(),
            b => b.IsEffectivelyVisible && ReferenceEquals(b.Command, Library.DeleteCommand));
        public void Select(string name)
        {
            foreach (var header in Library.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) Library.ToggleBlock(header.BlockKey);
            Library.SelectedRow = Library.Rows.First(r => r.Choice is { IsProject: false } c && c.Entry.Name == name);
            Layout();
        }
    }

    private static async Task<(MainWindowViewModel Main, Files Files, Dialogs Dialogs)> Workspace(int entries)
    {
        var files = new Files();
        var dialogs = new Dialogs();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs,
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        for (int i = 1; i <= entries; i++)
            Assert.Null(await main.SaveSectionAsync(new($"Entry {i:00}", new RectangleSectionGeometry(M(.01 + i * .001), M(.02)))));
        return (main, files, dialogs);
    }

    private static Page Show(MainWindowViewModel main, SectionLibraryViewModel library, Files files, Dialogs dialogs, int width, int height)
    {
        var view = new SectionLibraryView { DataContext = library };
        var window = new Window { Content = view };
        window.Show();
        var page = new Page(main, library, view, window, files, dialogs, width, height);
        page.Layout();
        return page;
    }

    private static async Task<Page> OpenManagement(int entries, int width = 1300, int height = 800)
    {
        var (main, files, dialogs) = await Workspace(entries);
        main.OpenLibrary(true);
        return Show(main, Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel), files, dialogs, width, height);
    }

    private static void Press(Control target, Key key) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DeletingAsksFirstAndKeepsTheEntryWhenCancelledOrNotWritten(bool confirmed, bool writeFails)
    {
        using var environment = new DesktopControlEnvironment();
        var page = await OpenManagement(2);
        page.Select("Entry 01");
        page.Dialogs.ConfirmLibraryDelete = confirmed;
        if (writeFails) page.Files.FailWritePath = "sections";

        page.DeleteButton.Command!.Execute(null);
        page.Layout();

        bool removed = confirmed && !writeFails;
        Assert.Equal(removed ? 1 : 2, page.Main.UserSections.All.Count);
        Assert.Equal(removed, page.Main.UserSections.Find("Entry 01") is null);
        Assert.Equal(writeFails, !string.IsNullOrEmpty(page.Library.StatusError));
        if (writeFails)
        {
            var error = page.Part<TextBlock>("StatusErrorText");
            Assert.True(error.IsEffectivelyVisible);
            Assert.Equal(page.Library.StatusError, error.Text);
        }
        page.Window.Close();
    }

    [Fact]
    public async Task TheDeleteKeyActsOnASelectedRowButNotFromTheSearchField()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await OpenManagement(2);
        page.Select("Entry 01");
        var search = page.Part<TextBox>("Search");
        Assert.True(search.Focus());

        Press(search, Key.Delete);
        Assert.Equal(2, page.Main.UserSections.All.Count);

        var list = page.Part<ListBox>("SectionEntries");
        Press(list.ContainerFromItem(page.Library.SelectedRow!)!, Key.Delete);
        Assert.Single(page.Main.UserSections.All);
        page.Window.Close();
    }

    [Fact]
    public async Task NothingCanBeDeletedWhileADefinitionIsBeingEdited()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await OpenManagement(2);
        page.Select("Entry 01");

        page.Library.EditCommand.Execute(null);
        page.Layout();

        Assert.NotNull(page.Library.Editor);
        Assert.False(page.Library.DeleteCommand.CanExecute(null));
        Assert.DoesNotContain(page.View.GetVisualDescendants().OfType<Button>(),
            b => b.IsEffectivelyVisible && ReferenceEquals(b.Command, page.Library.DeleteCommand));
        Press(page.Part<ListBox>("SectionEntries"), Key.Delete);
        Assert.Equal(2, page.Main.UserSections.All.Count);
        page.Window.Close();
    }

    [Theory]
    [InlineData("de-DE", 1)]
    [InlineData("en-US", 1)]
    [InlineData("de-DE", 1.5)]
    [InlineData("en-US", 1.5)]
    public async Task TheSaveActionKeepsItsPlaceThroughConflictFailureAndSuccess(string language, double scaling)
    {
        using var environment = new DesktopControlEnvironment(scaling);
        using var culture = new UiCultureScope(language);
        var (main, files, dialogs) = await Workspace(1);
        main.NewCommand.Execute(null);
        main.Setup.ShowSections();
        var editor = main.Setup.Definition!;
        var page = Show(main, editor.Host!, files, dialogs, 1100, 650);
        editor.SelectForm(SectionEditorType.Circle);
        Fill(editor);
        page.Layout();
        var button = page.Part<Button>("SaveLibraryButton");
        var message = page.Part<TechnicalTextBlock>("LibrarySaveMessage");
        var bounds = page.At(button);
        Assert.True(button.IsEffectivelyEnabled);
        Assert.False(message.IsEffectivelyVisible);
        // The button keeps its place; its width follows the label, which only changes once the entry is stored.
        void Check(string? text, bool enabled, bool stored = false)
        {
            page.Layout();
            var now = page.At(button);
            Assert.Equal(bounds.Position, now.Position);
            Assert.Equal(bounds.Height, now.Height);
            if (!stored) Assert.Equal(bounds.Width, now.Width);
            Assert.Equal(enabled, button.IsEffectivelyEnabled);
            Assert.Equal(text is not null, message.IsEffectivelyVisible);
            if (text is null) return;
            Assert.Equal(text, message.Text?.ToString());
            Assert.True(new Rect(page.View.Bounds.Size).Contains(page.At(message)), $"{page.At(message)}");
        }

        editor.BeginNameEdit();
        editor.PendingName = "Entry 01";
        Assert.True(editor.CommitName());
        Check(Strings.LibraryNameTaken, false);

        editor.BeginNameEdit();
        editor.PendingName = "Free";
        Assert.True(editor.CommitName());
        files.FailWritePath = "sections";
        Assert.False(await editor.SaveLibraryAsync());
        Check(Strings.LibrarySaveFailedShort, true);
        Assert.Single(main.UserSections.All);

        files.FailWritePath = null;
        Assert.True(await editor.SaveLibraryAsync());
        Check(null, false, stored: true);
        Assert.Equal(2, main.UserSections.All.Count);
        Assert.Equal(ProjectSetupPage.SectionDefinition, main.Setup.Page);
        page.Window.Close();
    }

    public static TheoryData<string, int, int> SmallPages => new()
    {
        { "de-DE", 1000, 600 }, { "en-US", 1000, 600 }, { "de-DE", 1300, 800 }, { "en-US", 1300, 800 },
    };

    [Theory]
    [MemberData(nameof(SmallPages))]
    public async Task ALongListScrollsToItsLastEntryAndTheActionsStayInTheWindow(string language, int width, int height)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        var page = await OpenManagement(40, width, height);
        page.Select("Entry 40");
        var list = page.Part<ListBox>("SectionEntries");

        list.ScrollIntoView(page.Library.SelectedRow!);
        page.Layout();

        var row = list.ContainerFromItem(page.Library.SelectedRow!)!;
        var inList = new Rect(row.TranslatePoint(default, list)!.Value, row.Bounds.Size);
        Assert.True(inList.Top >= -.5 && inList.Bottom <= list.Bounds.Height + .5, $"{inList} in {list.Bounds}");
        Assert.True(new Rect(page.View.Bounds.Size).Contains(page.At(page.DeleteButton)), $"{page.At(page.DeleteButton)}");
        Assert.True(new Rect(page.View.Bounds.Size).Contains(page.At(page.Part<TextBlock>("StatusCount"))));
        page.Window.Close();
    }
}
