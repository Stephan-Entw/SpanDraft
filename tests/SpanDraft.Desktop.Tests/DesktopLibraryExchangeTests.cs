using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// The import of several drawings through the real reading and preparation of the CAD import, and the dialogs of import and
/// export: every text fits, and the controls carry the decisions.
/// </summary>
[Collection("Avalonia")]
public sealed class DesktopLibraryExchangeTests
{
    private const string Sections = "section-library.json";

    public class DrawingFile : DispatchProxy
    {
        private string _name = ""; private byte[] _content = [];
        internal static IStorageFile Create(string name, byte[] content)
        {
            var file = Create<IStorageFile, DrawingFile>();
            ((DrawingFile)(object)file)._name = name; ((DrawingFile)(object)file)._content = content;
            return file;
        }
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_Name" => _name,
            nameof(IStorageFile.OpenReadAsync) => Task.FromResult<Stream>(new MemoryStream(_content)),
            _ => null
        };
    }

    private static string Rectangle(int width, int height, int x = 0) => FormattableString.Invariant(
        $"{x} 0 {x + width} 0|{x + width} 0 {x + width} {height}|{x + width} {height} {x} {height}|{x} {height} {x} 0");

    private static byte[] InMillimeters(string lines) => Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(CadProfileSelectionTests.Dxf(lines))
        .Replace("AC1015\n", "AC1015\n9\n$INSUNITS\n70\n4\n", StringComparison.Ordinal));

    private static void Until(Task task)
    {
        var clock = Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(20)) { Dispatcher.UIThread.RunJobs(); Thread.Yield(); }
        Assert.True(task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    private static SectionLibraryEntry Entry(string name, int width, string? group = null) =>
        new(name, new SpanDraft.Core.Sections.Parametric.RectangleSectionGeometry(Length.FromMeters(width * .001), Length.FromMeters(.01)), group);

    [Fact]
    public void SeveralDrawingsAreAddedWithOneSaveAndUnclearOnesAreNamed()
    {
        using var environment = new DesktopControlEnvironment(); using var culture = new UiCultureScope("de-DE");
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            var files = new Files(); files.Data[Sections] = SectionLibraryCodec.Serialize(new([Entry("A", 30)]));
            var dialogs = new Dialogs
            {
                Drawings =
                [
                    DrawingFile.Create("Leiste.dxf", InMillimeters(Rectangle(40, 10))),
                    DrawingFile.Create("Ohne Einheit.dxf", CadProfileSelectionTests.Dxf(Rectangle(50, 10))),
                    DrawingFile.Create("Zwei Profile.dxf", InMillimeters(Rectangle(40, 10) + "|" + Rectangle(40, 10, x: 100))),
                    DrawingFile.Create("Kaputt.dxf", "no drawing"u8.ToArray()),
                    DrawingFile.Create("Platte.dxf", InMillimeters(Rectangle(80, 20)))
                ]
            };
            dialogs.ImportAnswer = model =>
            {
                var rows = model.Rows.ToDictionary(r => r.Name);
                Assert.Equal(5, rows.Count); Assert.False(model.HasGroups);
                Assert.Equal(Strings.LibraryImportNew, rows["Leiste"].State);
                Assert.Equal(Strings.LibraryImportDrawingUnclear, rows["Zwei Profile"].State); Assert.False(rows["Zwei Profile"].HasChoices);
                Assert.Equal(Strings.LibraryImportDrawingUnclear, rows["Kaputt"].State);
                // A drawing without a unit could have another size: it is never added without a decision.
                Assert.Equal(Strings.CadImportUnitUnknown, rows["Ohne Einheit"].State); Assert.False(model.CanImport);
                rows["Ohne Einheit"].Choice = rows["Ohne Einheit"].Choices.Single(c => c.Action == LibraryImportAction.Skip);
                Assert.True(model.CanImport);
                return Task.FromResult(true);
            };
            var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(
                materialStore: new(files, "material-library.json"), sectionStore: new(files, Sections)));
            Until(main.Services.InitializeAsync());
            main.OpenLibrary(true);

            Until(main.ImportDrawingsAsync());

            Assert.Empty(dialogs.Errors); Assert.Single(dialogs.Imports); Assert.Single(dialogs.Information);
            Assert.Equal(["A", "Leiste", "Platte"], main.UserSections.All.Select(e => e.Name));
            Assert.Equal([Sections], files.Writes);
            var section = Assert.IsType<ContourSectionDefinition>(main.UserSections.Find("Platte")!.Section);
            Assert.Equal(.08 * .02, section.Area.SquareMeters, 12);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private static void ShowAndCheck(Control view, double width)
    {
        var window = new Window { Content = view, Width = width, SizeToContent = SizeToContent.Height };
        window.Show();
        window.Measure(new Size(width, double.PositiveInfinity)); window.Arrange(new Rect(window.DesiredSize));
        Dispatcher.UIThread.RunJobs();
        var area = new Rect(view.Bounds.Size);
        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).ToList();
        Assert.NotEmpty(texts);
        foreach (var text in texts)
        {
            Assert.True(text.TextLayout.Width <= text.Bounds.Width + 0.5, text.Text);
            var bounds = new Rect(text.Bounds.Size).TransformToAABB(text.TransformToVisual(view)!.Value);
            Assert.True(area.Contains(bounds), text.Text);
        }
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void TheImportPreviewShowsEveryDecisionWithoutClipping(string culture)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var library = new UserSectionLibrary([Entry("Leiste 40×10", 40), Entry("Leiste 50×10", 50)]);
        SectionLibraryEntry[] offers = [Entry("Neu", 70), Entry("Leiste 40×10", 41), Entry("Leiste 50×10", 50), Entry("Zwilling", 40), Entry("Neu", 90)];
        var plan = LibraryExchange.Plan(offers.Select(o => new LibraryImportCandidate<SectionLibraryEntry>(o.Name, o))
            .Append(new("#6", null)).Append(new("Ohne Einheit", Entry("Ohne Einheit", 77), Caution: Strings.CadImportUnitUnknown)), library);
        var model = LibraryImportModel.Of(plan, "Import", "bibliothek.json", Strings.LibraryImportChanged, groups: 2);
        model.Rows[0].Choice = model.Rows[0].Choices.Single(c => c.Action == LibraryImportAction.Rename);
        model.Rows[0].NewName = "Neu";
        var view = new LibraryImportView { DataContext = model };

        ShowAndCheck(view, 640);

        var boxes = view.GetVisualDescendants().OfType<ComboBox>().Where(c => c.IsEffectivelyVisible && c.DataContext is LibraryImportRow).ToList();
        Assert.Equal(model.Rows.Count(r => r.HasChoices), boxes.Count);
        // The control decides: choosing "replace" there reaches the plan.
        var row = (LibraryImportRow)boxes[0].DataContext!;
        boxes[0].SelectedItem = row.Choices.Single(c => c.Action == LibraryImportAction.Replace);
        Assert.Equal(LibraryImportAction.Replace, plan.Items.Single(i => i.State == LibraryImportState.NameTaken).Action);
        var all = view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "AllConflicts");
        all.SelectedItem = model.ConflictChoices.Single(c => c.Action == LibraryImportAction.Skip);
        Dispatcher.UIThread.RunJobs();
        Assert.All(model.Rows.Where(r => r.IsConflict), r => Assert.Equal(LibraryImportAction.Skip, r.Choice!.Action));
        Assert.True(model.CanImport);
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void TheExportShowsGroupsAndEntriesAndItsBoxesSelect(string culture)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var model = new LibraryExportModel("Export", [("Träger", ["A", "B"]), ("Leer", []), ("Rechtecke", ["C"])], null, n => n.ToString(CultureInfo.InvariantCulture));
        var view = new LibraryExportView { DataContext = model };

        ShowAndCheck(view, 520);

        var boxes = view.GetVisualDescendants().OfType<CheckBox>().Where(c => c.DataContext is LibraryExportRow).ToList();
        Assert.Equal(5, boxes.Count);
        boxes[1].IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(boxes[0].IsChecked); Assert.Equal(["B", "C"], model.Selected.Order());
        boxes[0].IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(boxes[1].IsChecked); Assert.True(view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "ExportAll").IsChecked);
    }
}
