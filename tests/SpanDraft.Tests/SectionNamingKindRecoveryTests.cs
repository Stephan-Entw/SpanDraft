using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-98: the regular project recovery of a beam with several sections of different naming kinds. The recovery is written by a confirmed
/// project change through the real serialization, read again, and restored through the restore path; every section keeps its geometry and
/// its kind, and after the restore a generated name follows further geometry changes while a chosen one stays.
/// </summary>
public sealed class SectionNamingKindRecoveryTests
{
    private const string Chosen = "Welle 80";

    private static RectangleSectionGeometry Rect(double b, double h) => new(M(b), M(h));
    private static CircleSectionGeometry Circle(double d) => new(M(d));

    private static ProjectState ThreeSections()
    {
        var steel = new Material("Test steel", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6), MaterialStrengthType.Re);
        var y = new SegmentBending.PlanarAxis(SectionAxisDesignation.Y);
        EditorSegment Segment(ISectionDefinition section, string? name) => new(steel, section, y, name) { Length = M(1) };
        var document = new EditorDocument([Segment(Rect(.1, .2), null), Segment(Circle(.08), Chosen), Segment(Rect(.06, .12), null)],
            [new EditorSupport(SupportId, M(0), SupportType.Fixed, "A")]);
        return new(document, new());
    }

    private static void Commit(SectionDefinitionViewModel vm, string key, string text)
    { var input = vm.Parameters.Single(i => i.Key == key); input.PendingText = text; Assert.True(input.Commit()); }

    /// <summary>Changes one parameter of one section through the project editor and confirms it like a user does; returns the editor's title after the change and before confirming.</summary>
    private static async Task<string> EditSectionAsync(App app, int segment, string key, string text)
    {
        app.Main.EditProject();
        app.Main.Setup.SelectedSegmentIndex = segment;
        app.Main.Setup.ShowSections();
        var editor = app.Main.Setup.Definition!;
        Commit(editor, key, text);
        string title = editor.DisplayName;
        Assert.True(await editor.ConfirmAsync());
        Assert.True(await app.Main.Setup.ConfirmAsync());
        return title;
    }

    private static void AssertSections(EditorDocument document, params (ISectionDefinition Section, string? Name)[] expected)
    {
        Assert.Equal(expected.Length, document.Segments.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.True(ProjectState.SectionContentEquals(expected[i].Section, document.Segments[i].Section), $"Section {i} differs.");
            Assert.Equal(expected[i].Name, document.Segments[i].SectionDisplayName);
        }
    }

    [Fact]
    public async Task EachSectionKeepsGeometryAndKindOfNameThroughTheRecoveryAndGeneratedNamesFollowFurtherChanges()
    {
        // 1. A project with a generated, a chosen and another generated section is opened from its file.
        var app = new App(create: false);
        string path = TestPath("Welle.spandraft");
        app.Files.Data[path] = ProjectFileCodec.Serialize(Regular(ThreeSections()));
        app.Dialogs.OpenPath = path;
        Assert.True(await app.Main.OpenAsync());
        AssertSections(app.Main.Editor!.Document, (Rect(.1, .2), null), (Circle(.08), Chosen), (Rect(.06, .12), null));
        Assert.False(app.HasRecovery);

        // 2. A confirmed change of the first section's geometry writes the recovery.
        await EditSectionAsync(app, 0, "h", "300");
        app.Delay.ReleaseAll(); await WaitFor(app.Recovery.DrainAsync());
        Assert.True(app.HasRecovery);
        AssertSections(app.Main.Editor!.Document, (Rect(.1, .3), null), (Circle(.08), Chosen), (Rect(.06, .12), null));

        // 3. The stored bytes are read again: the content is the session's, the kinds are per section.
        var snapshot = app.ProjectSnapshot()!;
        Assert.True(app.Main.Session!.CurrentRevision.State.ContentEquals(snapshot.State));
        AssertSections(snapshot.State.Document, (Rect(.1, .3), null), (Circle(.08), Chosen), (Rect(.06, .12), null));

        // 4. The project is restored through the restore path into a fresh workspace.
        var restored = new App(create: false);
        restored.Restore(snapshot, detached: true);
        Assert.True(restored.Main.Session!.IsDirty);
        AssertSections(restored.Main.Editor!.Document, (Rect(.1, .3), null), (Circle(.08), Chosen), (Rect(.06, .12), null));

        // 5. A generated name follows the next geometry change of its section and is still generated afterwards.
        string generated = await EditSectionAsync(restored, 2, "b", "80");
        Assert.Equal(SectionDisplay.Name(Rect(.08, .12), restored.Main.ResultPresentation), generated);
        AssertSections(restored.Main.Editor!.Document, (Rect(.1, .3), null), (Circle(.08), Chosen), (Rect(.08, .12), null));
        Assert.Equal(SectionDisplay.Name(Rect(.08, .12), restored.Main.ResultPresentation),
            SegmentLabels.SectionName(restored.Main.Editor.Document.Segments[2], restored.Main.ResultPresentation));

        // 6. A chosen name stays through the next geometry change of its section.
        string chosen = await EditSectionAsync(restored, 1, "d", "100");
        Assert.Equal(Chosen, chosen);
        AssertSections(restored.Main.Editor!.Document, (Rect(.1, .3), null), (Circle(.1), Chosen), (Rect(.08, .12), null));
    }
}
