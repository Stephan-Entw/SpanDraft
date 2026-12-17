using SpanDraft.Analysis;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-98: one chain through the real persistence of both worlds, for both kinds of name. A section is saved to the library, read again
/// by a fresh application, taken into a project, saved with the project, reopened, edited in its geometry, saved again, stored back into the
/// library and read once more. The kind of the name decides what each step keeps; nothing overwrites an entry on its own.
/// </summary>
public sealed class SectionNamingKindRoundTripTests
{
    private const string SectionsPath = "sections";

    /// <summary>One application start over shared files: the library file and the project file are the only state that crosses a start.</summary>
    private sealed class Application
    {
        public Files Files { get; }
        public Dialogs Dialogs { get; } = new();
        public MainWindowViewModel Main { get; }

        public Application(Files files)
        {
            Files = files;
            var storage = new TestRecoveryStorage();
            Main = new(analyze: b => BeamAnalysis.Analyze(b, allowInstalledGeometry: true), files: files, dialogs: Dialogs,
                recovery: new(storage, new Delay().Wait, () => Now), projectIdentities: Identities,
                services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, SectionsPath)));
        }

        public static async Task<Application> StartAsync(Files files, string? openProject = null)
        {
            var application = new Application(files);
            await application.Main.Services.InitializeAsync();
            if (openProject is not null)
            {
                application.Dialogs.OpenPath = openProject;
                Assert.True(await application.Main.OpenAsync());
            }
            return application;
        }

        public SectionLibraryViewModel OpenLibraryForSelection()
        {
            Main.OpenLibrary(true, forSelection: true);
            var list = Assert.IsType<SectionLibraryViewModel>(Main.CurrentViewModel);
            foreach (var header in list.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) list.ToggleBlock(header.BlockKey);
            return list;
        }

        public EditorSegment Segment => Assert.Single(Main.Editor!.Document.Segments);
    }

    private static UserSectionLibrary Stored(Files files) => SectionLibraryCodec.Deserialize(files.Data[SectionsPath]);
    private static RectangleSectionGeometry Rect(double b, double h) => new(M(b), M(h));

    private static void Commit(SectionDefinitionViewModel vm, string key, string text)
    { var input = vm.Parameters.Single(i => i.Key == key); input.PendingText = text; Assert.True(input.Commit()); }

    private static void Rename(SectionDefinitionViewModel vm, string name)
    { vm.BeginNameEdit(); vm.PendingName = name; Assert.True(vm.CommitName()); }

    private static void AssertRectangle(ISectionDefinition? section, double b, double h)
    {
        var rectangle = Assert.IsType<RectangleSectionGeometry>(section);
        Assert.Equal((M(b), M(h)), (rectangle.Width, rectangle.Height));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EachKindOfNameSurvivesLibraryProjectGeometryEditAndTheWayBackToTheLibrary(bool automatic)
    {
        var files = new Files();

        // 1. Library: the entry is stored under the name of its kind.
        var first = await Application.StartAsync(files);
        string storedName = automatic ? SectionDisplay.Name(Rect(.1, .2), first.Main.ResultPresentation) : "Welle 80";
        Assert.Null(await first.Main.SaveSectionAsync(new(storedName, Rect(.1, .2), isAutomaticName: automatic)));

        // 2. A fresh start reads the entry back with its kind and takes it over into a new project.
        var second = await Application.StartAsync(files);
        var entry = Assert.Single(Stored(files).All);
        Assert.Equal((storedName, automatic), (entry.Name, entry.IsAutomaticName));
        second.Main.NewCommand.Execute(null);
        CompleteSetup(second.Main);
        var list = second.OpenLibraryForSelection();
        list.Selected = Assert.Single(list.Entries, e => !e.IsProject);
        list.UseCommand.Execute(null);
        // A generated entry is an unnamed section of the project; a chosen one carries its name.
        Assert.Equal(automatic ? null : storedName, second.Main.Setup.SectionDisplayName);
        second.Main.Setup.ApplyCommand.Execute(null);
        Assert.Equal(automatic ? null : storedName, second.Segment.SectionDisplayName);
        AssertRectangle(second.Segment.Section, .1, .2);
        Assert.True(await second.Main.SaveAsync());
        string path = second.Main.Session!.FilePath!;

        // 3. The project file keeps the kind: reopened, the segment is generated or chosen as before.
        var third = await Application.StartAsync(files, path);
        Assert.Equal(automatic ? null : storedName, third.Segment.SectionDisplayName);
        AssertRectangle(third.Segment.Section, .1, .2);

        // 4. Editing the geometry in the project changes the section, never the kind, and never touches the library.
        var libraryBytes = files.Data[SectionsPath].ToArray();
        third.Main.EditProject();
        third.Main.Setup.ShowSections();
        var editor = third.Main.Setup.Definition!;
        Assert.Equal(!automatic, editor.HasCustomName);
        Assert.Equal(storedName, editor.DisplayName);
        Commit(editor, "h", "300");
        // A generated name follows the geometry, a chosen one stays.
        string editedName = SectionDisplay.Name(Rect(.1, .3), third.Main.ResultPresentation);
        Assert.Equal(automatic ? editedName : storedName, editor.DisplayName);
        Assert.True(await editor.ConfirmAsync());
        Assert.True(await third.Main.Setup.ConfirmAsync());
        Assert.Equal(automatic ? null : storedName, third.Segment.SectionDisplayName);
        AssertRectangle(third.Segment.Section, .1, .3);
        Assert.Equal(libraryBytes, files.Data[SectionsPath]);
        Assert.True(await third.Main.SaveAsync());

        // 5. The edited project reopens with the edited section and the same kind.
        var fourth = await Application.StartAsync(files, path);
        Assert.Equal(automatic ? null : storedName, fourth.Segment.SectionDisplayName);
        AssertRectangle(fourth.Segment.Section, .1, .3);

        // 6. The way back: the project's section is offered to the library under its own kind of name.
        fourth.Main.EditProject();
        var back = fourth.OpenLibraryForSelection();
        back.Selected = Assert.Single(back.Entries, e => e.IsProject);
        back.CopyCommand.Execute(null);
        var copy = back.Editor!;
        Assert.Equal(!automatic, copy.HasCustomName);
        if (automatic)
        {
            Assert.Equal(editedName, copy.DisplayName);
            Assert.True(await copy.ConfirmAsync());
        }
        else
        {
            // The chosen name is taken by the older definition: nothing is suffixed, merged or overwritten.
            Assert.Equal(storedName, copy.DisplayName);
            Assert.False(copy.CanConfirm);
            Assert.False(await copy.ConfirmAsync());
            Assert.Equal(libraryBytes, files.Data[SectionsPath]);
            Rename(copy, "Welle 80 hoch");
            Assert.True(await copy.ConfirmAsync());
        }

        // 7. A last fresh start: both entries exist with their definitions and kinds, the old one untouched.
        var last = await Application.StartAsync(files);
        var entries = Stored(files).All.OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
        Assert.Equal(2, entries.Count);
        var old = Assert.Single(entries, e => e.Name == storedName);
        var added = Assert.Single(entries, e => e.Name != storedName);
        AssertRectangle(old.Section, .1, .2);
        AssertRectangle(added.Section, .1, .3);
        Assert.Equal(automatic, old.IsAutomaticName);
        Assert.Equal(automatic, added.IsAutomaticName);
        Assert.Equal(automatic ? editedName : "Welle 80 hoch", added.Name);
        Assert.Equal(2, last.Main.UserSections.All.Count);
    }
}
