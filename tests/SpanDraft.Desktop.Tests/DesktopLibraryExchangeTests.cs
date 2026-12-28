using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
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

    private static byte[] WithText(byte[] dxf, int x, int y) => Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(dxf)
        .Replace("ENTITIES\n", FormattableString.Invariant($"ENTITIES\n0\nTEXT\n8\n0\n10\n{x}\n20\n{y}\n30\n0\n40\n5\n1\nS235\n"), StringComparison.Ordinal));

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
                    // The sheet around a solid profile must not become a section of its own.
                    DrawingFile.Create("Blatt.dxf", WithText(InMillimeters(Rectangle(40, 10, x: 50) + "|-10 -20 200 -20|200 -20 200 130|200 130 -10 130|-10 130 -10 -20"), 150, -10)),
                    DrawingFile.Create("Kaputt.dxf", "no drawing"u8.ToArray()),
                    DrawingFile.Create("Platte.dxf", InMillimeters(Rectangle(80, 20)))
                ]
            };
            dialogs.ImportAnswer = model =>
            {
                var rows = model.Rows.ToDictionary(r => r.Name);
                Assert.Equal(6, rows.Count); Assert.False(model.HasGroups);
                Assert.Equal(Strings.LibraryImportNew, rows["Leiste"].State);
                Assert.Equal(Strings.LibraryImportDrawingUnclear, rows["Zwei Profile"].State); Assert.False(rows["Zwei Profile"].HasChoices);
                Assert.Equal(Strings.LibraryImportDrawingUnclear, rows["Blatt"].State);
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

        ShowAndCheck(view, 760);

        // Every value stands below its heading, and a row without a choice still says what happens.
        var headings = view.FindControl<Border>("ImportHeader")!.GetVisualDescendants().OfType<TextBlock>().ToArray();
        Assert.Equal([Strings.LibraryImportEntry, Strings.LibraryHistoryStatus, Strings.LibraryImportAction], headings.Select(h => h.Text));
        double Left(Visual v) => Math.Round(v.TranslatePoint(default, view)!.Value.X);
        foreach (var line in view.GetVisualDescendants().OfType<ListBoxItem>())
        {
            var data = (LibraryImportRow)line.DataContext!;
            var parts = line.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToList();
            Assert.Equal(Left(headings[0]), Left(parts.OfType<LibraryEntryIcon>().Single()));
            Assert.Equal(Left(headings[1]), parts.OfType<TextBlock>().Where(t => t.Text == data.State).Max(Left));
            if (data.HasChoices) Assert.Equal(Left(headings[2]), Left(parts.OfType<ComboBox>().Single()));
            else Assert.Equal(Strings.LibraryImportSkip, parts.OfType<TextBlock>().Single(t => t.Name == "FixedAction").Text);
        }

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

    private static (Window Dialog, Task<bool> Answer) OpenImport(LibraryImportModel model)
    {
        var owner = new Window { Width = 1100, Height = 700 }; owner.Show();
        var answer = ((IProjectDialogs)new ProjectDialogs(owner)).ConfirmLibraryImportAsync(model);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(owner.OwnedWindows);
        Arrange(dialog);
        return (dialog, answer);
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public async Task TheImportDialogKeepsItsSizeAndCountsBesideItsButtons(string culture)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var library = new UserSectionLibrary([Entry("Leiste 40×10", 40), Entry("Leiste 50×10", 50)]);
        SectionLibraryEntry[] offers = [Entry("Neu", 70), Entry("Leiste 40×10", 41), Entry("Leiste 50×10", 50), Entry("Zwilling", 40), Entry("Neu", 90)];
        var plan = LibraryExchange.Plan(offers.Select(o => new LibraryImportCandidate<SectionLibraryEntry>(o.Name, o))
            .Append(new("Kaputt", null)).Append(new("Ohne Einheit", Entry("Ohne Einheit", 77), Caution: Strings.CadImportUnitUnknown)), library);
        var model = LibraryImportModel.Of(plan, string.Format(CultureInfo.CurrentCulture, Strings.LibraryImportTitle, Strings.LibraryNounSections), "bibliothek.json", null, groups: 2);
        var (dialog, answer) = OpenImport(model);
        try
        {
            Picture(dialog, "import-" + culture);
            double height = dialog.Bounds.Height;
            var button = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsDefault);
            var note = dialog.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == model.Summary);
            Assert.Same(button.FindAncestorOfType<Border>(), note.FindAncestorOfType<Border>());
            Assert.True(note.TextLayout.Width <= note.Bounds.Width + .5); Assert.False(button.IsEnabled);
            var row = model.Rows.First(r => r.IsConflict);
            row.Choice = row.Choices.Single(c => c.Action == LibraryImportAction.Rename); row.NewName = "Zwilling";
            Arrange(dialog); Picture(dialog, "import-rename-" + culture);
            Assert.Equal(height, dialog.Bounds.Height);
            // The problem of the new name stands beside it.
            var input = dialog.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible);
            var problem = dialog.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == row.Problem);
            Assert.True(problem.IsEffectivelyVisible);
            Assert.InRange(problem.TranslatePoint(new(0, problem.Bounds.Height / 2), input)!.Value.Y, 0, input.Bounds.Height);
            Assert.True(problem.TranslatePoint(default, input)!.Value.X >= input.Bounds.Width);
            model.AllConflicts = model.ConflictChoices.Single(c => c.Action == LibraryImportAction.Skip);
            foreach (var open in model.Rows.Where(r => r.Choice is null)) open.Choice = open.Choices.Single(c => c.Action == LibraryImportAction.Skip);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(model.Summary, note.Text); Assert.Equal(model.CanImport, button.IsEnabled); Assert.True(button.IsEnabled);
        }
        finally { dialog.Close(); Dispatcher.UIThread.RunJobs(); }
        Assert.True(answer.IsCompleted); Assert.False(await answer);
    }

    [Fact]
    public void TabReachesEveryDecisionOfALongImportAndScrollingChangesNone()
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope("de-DE");
        var library = new UserSectionLibrary(Enumerable.Range(1, 40).Select(i => Entry($"P{i}", i)));
        var plan = LibraryExchange.Plan(Enumerable.Range(1, 40).Select(i => new LibraryImportCandidate<SectionLibraryEntry>($"P{i}", Entry($"P{i}", 100 + i))), library);
        var model = LibraryImportModel.Of(plan, "Import", "bibliothek.json", null, groups: 0);
        for (int i = 0; i < 40; i += 2) model.Rows[i].Choice = model.Rows[i].Choices.Single(c => c.Action == LibraryImportAction.Replace);
        var before = model.Rows.Select(r => r.Choice?.Action).ToArray();
        var (dialog, _) = OpenImport(model);
        try
        {
            var reached = new List<string>();
            dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "AllConflicts").Focus(NavigationMethod.Tab);
            for (int i = 0; i < 60; i++)
            {
                Press(dialog, Key.Tab); Arrange(dialog);
                if (dialog.FocusManager!.GetFocusedElement() is not Control { DataContext: LibraryImportRow row } next) break;
                reached.Add(row.Name);
                var area = next.FindAncestorOfType<ListBox>()!;
                double top = next.TranslatePoint(default, area)!.Value.Y;
                Assert.True(top >= 0 && top + next.Bounds.Height <= area.Bounds.Height + .5, $"{row.Name}: {top} of {area.Bounds.Height}");
                // What the box shows is what is decided.
                Assert.Equal(row.Choice, Assert.IsType<ComboBox>(next).SelectedItem);
            }
            Assert.Equal(model.Rows.Select(r => r.Name), reached);
            Assert.Equal(before, model.Rows.Select(r => r.Choice?.Action));
            // After the last decision Tab leaves the list, and Shift+Tab comes back through the new name of a renamed entry.
            Assert.IsType<Button>(dialog.FocusManager!.GetFocusedElement());
            var last = model.Rows[^1];
            var list = dialog.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "ImportRows");
            var scroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            // A decision moves nothing: the list stays where it is, and the keyboard stays at the box, also in the last line.
            foreach (int index in new[] { 39, 20, 21, 5, 39 })
            {
                var row = model.Rows[index];
                list.ScrollIntoView(row); Arrange(dialog);
                var box = list.ContainerFromItem(row)!.GetVisualDescendants().OfType<ComboBox>().Single();
                box.Focus(NavigationMethod.Tab); Arrange(dialog);
                double offset = scroll.Offset.Y, height = list.ContainerFromItem(row)!.Bounds.Height;
                box.SelectedItem = row.Choices.Single(c => c.Action == LibraryImportAction.Rename); row.NewName = "P1"; Arrange(dialog);
                Assert.True(row.ShowsProblem);
                Assert.Equal((offset, height), (scroll.Offset.Y, list.ContainerFromItem(row)!.Bounds.Height));
                Assert.Same(row, (dialog.FocusManager.GetFocusedElement() as ComboBox)?.DataContext);
            }
            // Tab goes on to the new name.
            Press(dialog, Key.Tab);
            var name = Assert.IsType<TextBox>(dialog.FocusManager.GetFocusedElement());
            Assert.Same(last, name.DataContext);
            name.Focus(NavigationMethod.Tab);
            Press(dialog, Key.Tab, KeyModifiers.Shift);
            Assert.Same(last, Assert.IsType<ComboBox>(dialog.FocusManager.GetFocusedElement()).DataContext);
            // Three more lines are renamed by now, each with a new name on the way.
            for (int i = 0; i < 39 + 3; i++) { Press(dialog, Key.Tab, KeyModifiers.Shift); Arrange(dialog); }
            Assert.Same(model.Rows[0], Assert.IsType<ComboBox>(dialog.FocusManager.GetFocusedElement()).DataContext);
        }
        finally { dialog.Close(); Dispatcher.UIThread.RunJobs(); }
    }

    private static LibraryExportEntry[] Offers(params string[] names) => names.Select(n => new LibraryExportEntry(n, n, SectionEditorType.Rectangle)).ToArray();

    private static LibraryExportModel Export(string? chosen = null) => new(string.Format(CultureInfo.CurrentCulture, Strings.LibraryExportTitle, Strings.LibraryNounSections),
        [("Träger", Offers("Leiste 40 × 10 mm", "Leiste 50 × 10 mm", "Platte")), ("Leer", []), ("Rechtecke", Offers("Rechteck 50 × 50 mm")), ("Kreis", Offers("Rohr", "Welle"))],
        chosen, (selected, all) => string.Format(CultureInfo.CurrentCulture, Strings.SectionLibraryFilteredCount, selected, all));

    private static void Arrange(Window window)
    {
        window.ApplyTemplate();
        for (int i = 0; i < 3; i++)
        {
            window.Measure(new Size(window.Width, 800)); window.Arrange(new Rect(window.DesiredSize));
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void Picture(Window window, string name)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TestResults", "library"); Directory.CreateDirectory(directory);
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)window.Bounds.Width * 2, (int)window.Bounds.Height * 2), new Vector(192, 192));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    /// <summary>The real dialog with its buttons, as the page opens it.</summary>
    private static (Window Dialog, Task<bool> Answer, LibraryExportView View) OpenExport(LibraryExportModel model)
    {
        var owner = new Window { Width = 1100, Height = 700 }; owner.Show();
        var answer = ((IProjectDialogs)new ProjectDialogs(owner)).ChooseLibraryExportAsync(model);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(owner.OwnedWindows);
        Arrange(dialog);
        var view = dialog.GetVisualDescendants().OfType<LibraryExportView>().Single();
        return (dialog, answer, view);
    }

    private static void Press(Window window, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var target = window.FocusManager?.GetFocusedElement() as Interactive ?? window;
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = target });
        Dispatcher.UIThread.RunJobs();
    }

    private static LibraryExportRow? Focused(Window window) => (window.FocusManager?.GetFocusedElement() as ListBoxItem)?.DataContext as LibraryExportRow;

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void TheExportShowsGroupsAndEntriesAndItsBoxesSelect(string culture)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var model = Export();
        foreach (var group in model.Rows.Where(r => r.IsGroup)) model.SetExpanded(group, true);
        var view = new LibraryExportView { DataContext = model };

        ShowAndCheck(view, 640);

        var boxes = view.GetVisualDescendants().OfType<CheckBox>().Where(c => c.DataContext is LibraryExportRow).ToList();
        Assert.Equal(9, boxes.Count);
        boxes[1].IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(boxes[0].IsChecked); Assert.DoesNotContain("Leiste 40 × 10 mm", model.Selected); Assert.Equal(5, model.Selected.Count);
        boxes[0].IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(boxes[1].IsChecked); Assert.True(view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "ExportAll").IsChecked);
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public async Task TheExportDialogStartsWithTheChosenEntryAndCountsBesideItsButtons(string culture)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var model = Export("Leiste 50 × 10 mm");
        var (dialog, answer, view) = OpenExport(model);
        try
        {
            Picture(dialog, "export-chosen-" + culture);
            double height = dialog.Bounds.Height;
            // Only the group with the chosen entry is open; the boxes of the groups and of the heading stand in one line.
            Assert.Equal(["Träger", "Leiste 40 × 10 mm", "Leiste 50 × 10 mm", "Platte", "Rechtecke", "Kreis"], model.VisibleRows.Select(r => r.Title));
            var boxes = view.GetVisualDescendants().OfType<CheckBox>().Where(b => b.IsEffectivelyVisible).ToList();
            Assert.Single(boxes.Where(b => b.DataContext is not LibraryExportRow { IsGroup: false }).Select(b => Math.Round(b.TranslatePoint(default, view)!.Value.X)).Distinct());
            var all = boxes.Single(b => b.Name == "ExportAll");
            Assert.Null(all.IsChecked);
            // The number stands in the footer, in line with the buttons and clear of them.
            var button = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsDefault);
            var note = dialog.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == model.Summary);
            var footer = button.FindAncestorOfType<Border>()!;
            Assert.Contains("dialogFooter", footer.Classes); Assert.Same(footer, note.FindAncestorOfType<Border>());
            Assert.True(note.TextLayout.Width <= note.Bounds.Width + .5);
            // A click on a partial box selects everything, the next one nothing; then there is nothing to export.
            void Click(CheckBox box) { box.Focus(NavigationMethod.Tab); box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space }); box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.Space }); Dispatcher.UIThread.RunJobs(); }
            Click(all); Assert.True(all.IsChecked); Assert.Equal(6, model.Selected.Count); Assert.Equal(model.Summary, note.Text);
            Click(all); Assert.False(all.IsChecked); Assert.Empty(model.Selected); Assert.False(button.IsEnabled);
            // Opening groups and searching leave the size of the dialog alone.
            foreach (var group in model.Rows.Where(r => r.IsGroup)) model.SetExpanded(group, true);
            Arrange(dialog); Picture(dialog, "export-open-" + culture); Assert.Equal(height, dialog.Bounds.Height);
            model.Search = "nothing like it"; Arrange(dialog); Picture(dialog, "export-none-" + culture);
            Assert.Equal(height, dialog.Bounds.Height); Assert.False(all.IsEnabled);
            Assert.True(view.FindControl<TextBlock>("ExportNoHits")!.IsEffectivelyVisible);
        }
        finally { dialog.Close(); Dispatcher.UIThread.RunJobs(); }
        var closed = Assert.IsType<Task<bool>>(answer); Assert.True(closed.IsCompleted); Assert.False(await closed);
    }

    [Fact]
    public async Task TheExportCanBeDoneWithTheKeyboardAlone()
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope("de-DE");
        var model = Export();
        var (dialog, answer, view) = OpenExport(model);
        // The dialog starts in the search. Down goes to the list, which is one stop; every group is closed.
        Assert.True(view.FindControl<TextBox>("ExportSearch")!.IsKeyboardFocusWithin);
        Assert.Equal(3, model.VisibleRows.Count);
        Press(dialog, Key.Down); Assert.Equal("Träger", Focused(dialog)?.Title);
        Press(dialog, Key.Space); Assert.False(model.Rows[0].IsSelected);
        Press(dialog, Key.Right); Assert.True(model.Rows[0].IsExpanded); Assert.Equal("Träger", Focused(dialog)?.Title);
        Arrange(dialog);
        Press(dialog, Key.Down); Assert.Equal("Leiste 40 × 10 mm", Focused(dialog)?.Title);
        Press(dialog, Key.Space); Assert.Null(model.Rows[0].IsSelected);
        Picture(dialog, "export-keyboard");
        // The line of the keyboard is marked.
        var line = (ListBoxItem)dialog.FocusManager!.GetFocusedElement()!;
        var mark = line.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
        Assert.True(ReferenceEquals(Application.Current!.FindResource("AccentSubtle"), mark.Background), string.Join(' ', line.Classes) + " " + mark.Background);
        Press(dialog, Key.Left); Assert.Equal("Träger", Focused(dialog)?.Title);
        Press(dialog, Key.Left); Assert.False(model.Rows[0].IsExpanded); Assert.Equal("Träger", Focused(dialog)?.Title);

        // Enter in a search goes to the first hit and does not confirm yet.
        view.FindControl<TextBox>("ExportSearch")!.Focus(); model.Search = "well"; Arrange(dialog);
        Press(dialog, Key.Enter); Assert.False(answer.IsCompleted); Assert.Equal("Welle", Focused(dialog)?.Title);
        Press(dialog, Key.Space);
        // Enter in the list confirms.
        Press(dialog, Key.Enter);
        Assert.True(answer.IsCompleted); Assert.True(await answer);
        Assert.Equal(["Leiste 40 × 10 mm", "Rechteck 50 × 50 mm", "Rohr"], model.Selected.Order(StringComparer.Ordinal));
    }
}
