using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-98 B: the headings of the section and the material table stand over the cells of their rows, with and without a scrollbar,
/// at every window size, scaling and language. The tests compare real layout coordinates of heading and cell, not widths alone.
/// </summary>
[Collection("Avalonia")]
public sealed class TableColumnAlignmentTests
{
    /// <summary>Half a DIP at a scaling of 1; at another scaling layout rounds to whole device pixels, so one device pixel.</summary>
    private static double ToleranceAt(double scaling) => scaling == 1 ? 0.5 : 1 / scaling + 0.01;

    private static double Left(Control control, Visual reference) => control.TranslatePoint(default, reference)!.Value.X;
    private static double Right(Control control, Visual reference) => Left(control, reference) + control.Bounds.Width;

    // ---- section table ------------------------------------------------------------------------------------------------------

    private sealed record SectionTable(Window Window, SectionLibraryView View, ListBox List, SectionLibraryViewModel Library, MainWindowViewModel Main)
    {
        public Grid Header => View.FindControl<Grid>("ColumnHeader")!;
        public Border Band => View.FindControl<Border>("ColumnHeaderBand")!;
        public ScrollViewer Scroll => List.GetVisualDescendants().OfType<ScrollViewer>().First();
        public void Arrange(int width, int height) { ArrangeSection(Window, width, height); ArrangeSection(Window, width, height); }
    }

    private static async Task<SectionTable> OpenSections(int entries, int width, int height, bool scrollbarTakesSpace, bool select = true)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        for (int i = 0; i < entries; i++)
            Assert.Null(await main.SaveSectionAsync(new($"Plate {i:D2}", new RectangleSectionGeometry(M(.1 + i * .001), M(.02 + i * .0005)))));
        main.OpenLibrary(true);
        var library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        foreach (var header in library.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) library.ToggleBlock(header.BlockKey);
        var view = new SectionLibraryView { DataContext = library };
        var list = view.FindControl<ListBox>("SectionEntries")!;
        // The scrollbar of the list is laid out over the rows by default; the other way round must hold as well.
        if (scrollbarTakesSpace) ScrollViewer.SetAllowAutoHide(list, false);
        var window = new Window { Content = view };
        window.Show();
        var table = new SectionTable(window, view, list, library, main);
        table.Arrange(width, height);
        if (select) library.SelectedRow = library.Rows.First(r => r.Choice is { IsProject: false });
        table.Arrange(width, height);
        return table;
    }

    private static ListBoxItem FirstRow(SectionTable table) => table.List.GetVisualDescendants().OfType<ListBoxItem>()
        .First(i => i.IsEffectivelyVisible && i.Bounds.Height > 0 && i.DataContext is SectionListRow { IsHeader: false });

    /// <summary>The heading of every shown column over the matching cell of a real row: left edge of the name, right edges of the values and the star column.</summary>
    private static void AssertSectionAligned(SectionTable table, string state, double scaling = 1)
    {
        double Tolerance = ToleranceAt(scaling);
        var view = table.View;
        var row = FirstRow(table);
        var data = (SectionListRow)row.DataContext!;
        var cells = row.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToList();
        var name = cells.OfType<TextBlock>().First(t => t.Text == data.DisplayName);
        var star = cells.OfType<Button>().First(b => b.Classes.Contains("star"));
        var headings = table.Header.Children.OfType<Button>().OrderBy(Grid.GetColumn).ToList();

        // The heading band reaches both edges of the table, whatever the scrollbar does to the rows.
        Assert.Equal(0, table.Band.TranslatePoint(default, table.List)!.Value.X, Tolerance);
        Assert.Equal(table.List.Bounds.Width, table.Band.Bounds.Width, Tolerance);

        var nameHeading = headings[0].GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible);
        Assert.True(Math.Abs(Left(nameHeading, view) - Left(name, view)) <= Tolerance,
            $"{state}: name heading starts at {Left(nameHeading, view):F1}, the name in the row at {Left(name, view):F1}");
        Assert.True(Math.Abs(Right(table.Header, view) - Right(star, view)) <= Tolerance,
            $"{state}: the star column ends at {Right(table.Header, view):F1} in the heading and at {Right(star, view):F1} in the row");

        if (headings.Count > 1)
        {
            var values = cells.OfType<TextBlock>().Where(t => t.TextAlignment == TextAlignment.Right && t != name).ToList();
            Assert.Equal(4, values.Count);
            for (int i = 0; i < 4; i++)
                Assert.True(Math.Abs(Right(headings[i + 1], view) - Right(values[i], view)) <= Tolerance,
                    $"{state}: value column {i} ends at {Right(headings[i + 1], view):F1} in the heading and at {Right(values[i], view):F1} in the row");
        }
        else Assert.False(table.Library.ShowValueColumns);
    }

    [Theory]
    [InlineData(3, 1300, 800, false)]
    [InlineData(80, 1300, 800, false)]
    [InlineData(80, 1100, 650, false)]
    [InlineData(80, 1700, 1100, false)]
    [InlineData(3, 1300, 800, true)]
    [InlineData(80, 1300, 800, true)]
    [InlineData(80, 1100, 650, true)]
    [InlineData(80, 1700, 1100, true)]
    public async Task TheSectionHeadingsStandOverTheCellsOfTheRowsWithAndWithoutAScrollbar(int entries, int width, int height, bool scrollbarTakesSpace)
    {
        using var environment = new DesktopControlEnvironment();
        var table = await OpenSections(entries, width, height, scrollbarTakesSpace);
        bool scrolls = table.Scroll.Extent.Height > table.Scroll.Viewport.Height + 0.5;
        Assert.Equal(entries > 20, scrolls);
        if (scrolls)
        {
            // The two arrangements the contract has to hold for: rows beside the scrollbar or under it.
            double reserved = table.Scroll.Bounds.Width - table.Scroll.Viewport.Width;
            if (scrollbarTakesSpace) Assert.True(reserved > 8, $"the scrollbar takes {reserved} from the rows");
            else Assert.Equal(0, reserved, 0.5);
        }
        AssertSectionAligned(table, $"{entries} entries, {width}×{height}, scrollbar {(scrollbarTakesSpace ? "beside" : "over")} the rows");
        table.Window.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSectionHeadingsFollowTheScrollbarWhenItAppearsAndDisappearsAndWhenTheWindowIsResized(bool scrollbarTakesSpace)
    {
        using var environment = new DesktopControlEnvironment();
        var table = await OpenSections(80, 1300, 800, scrollbarTakesSpace);
        AssertSectionAligned(table, "scrolling list");
        // Fewer rows than the window shows: no scrollbar any more.
        table.Library.Search = "Plate 0";
        table.Arrange(1300, 800);
        Assert.True(table.Scroll.Extent.Height <= table.Scroll.Viewport.Height + 0.5, "the hits fit: no scrollbar");
        AssertSectionAligned(table, "filtered list");
        table.Library.Search = "";
        table.Arrange(1300, 800);
        Assert.True(table.Scroll.Extent.Height > table.Scroll.Viewport.Height + 0.5, "the whole list scrolls again");
        foreach (var (w, h) in new[] { (1100, 650), (1700, 1100), (1300, 800), (1150, 700) })
        {
            table.Arrange(w, h);
            AssertSectionAligned(table, $"resized to {w}×{h}");
        }
        table.Window.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSectionHeadingsStayAlignedWhileTheSortIndicatorMoves(bool scrollbarTakesSpace)
    {
        using var environment = new DesktopControlEnvironment();
        var table = await OpenSections(80, 1300, 800, scrollbarTakesSpace);
        foreach (var column in new[] { SectionListColumn.Iy, SectionListColumn.Iy, SectionListColumn.Wz, SectionListColumn.Name, SectionListColumn.Name })
        {
            table.Library.SortBy(column);
            table.Arrange(1300, 800);
            AssertSectionAligned(table, $"sorted by {column} {(table.Library.SortDescending ? "descending" : "ascending")}");
        }
        table.Window.Close();
    }

    [Fact]
    public async Task TheSectionHeadingsStayAlignedWhenTheValueColumnsAreHiddenWhileEditingAndShownAgain()
    {
        using var environment = new DesktopControlEnvironment();
        var table = await OpenSections(80, 1100, 650, scrollbarTakesSpace: false);
        Assert.True(table.Library.ShowValueColumns);
        Assert.Equal(6, table.Header.ColumnDefinitions.Count);
        AssertSectionAligned(table, "before editing");

        table.Library.EditCommand.Execute(null);
        table.Arrange(1100, 650);
        // Narrow list while editing: only name and favorite remain, and still stand over their cells.
        Assert.False(table.Library.ShowValueColumns);
        Assert.Equal(2, table.Header.ColumnDefinitions.Count);
        AssertSectionAligned(table, "editing, value columns hidden");

        Assert.True(await table.Library.TryLeaveEditAsync());
        table.Arrange(1100, 650);
        Assert.True(table.Library.ShowValueColumns);
        Assert.Equal(6, table.Header.ColumnDefinitions.Count);
        AssertSectionAligned(table, "value columns shown again");
        table.Window.Close();
    }

    [Theory]
    [InlineData("de-DE", 1.0)]
    [InlineData("en-US", 1.0)]
    [InlineData("de-DE", 1.25)]
    [InlineData("en-US", 1.5)]
    [InlineData("de-DE", 2.0)]
    public async Task TheSectionHeadingsStayAlignedInBothLanguagesAndAtEveryScaling(string language, double scaling)
    {
        using var language_ = new UiCultureScope(language);
        using var environment = new DesktopControlEnvironment(scaling);
        var table = await OpenSections(80, 1300, 800, scrollbarTakesSpace: false);
        AssertSectionAligned(table, $"{language}, scaling {scaling}", scaling);
        table.Window.Close();
        var beside = await OpenSections(80, 1300, 800, scrollbarTakesSpace: true);
        AssertSectionAligned(beside, $"{language}, scaling {scaling}, scrollbar beside the rows", scaling);
        beside.Window.Close();
    }

    // ---- material table -----------------------------------------------------------------------------------------------------

    private sealed record MaterialTable(Window Window, MaterialSelectionView View, ListBox List)
    {
        public MaterialTableColumns Header => List.GetVisualDescendants().OfType<MaterialTableColumns>().Single(c => c.Name == "MaterialTableHeader");
        public ScrollViewer Scroll => List.GetVisualDescendants().OfType<ScrollViewer>().First();
        public void Arrange(int width, int height) { ArrangeSection(Window, width, height); ArrangeSection(Window, width, height); }
    }

    private static async Task<MaterialTable> OpenMaterials(int width, int height)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(), services: TestServices.Create(materialStore: new(files, "materials")));
        main.NewCommand.Execute(null);
        await main.Services.InitializeAsync();
        main.Setup.SelectedMaterial = main.BuiltInMaterials!.All[0];
        var window = new Window { Content = new ProjectSetupView { DataContext = main.Setup }, Width = width, Height = height };
        window.Show();
        main.Setup.ShowMaterials();
        ArrangeSection(window, width, height);
        var view = Assert.Single(window.GetVisualDescendants().OfType<MaterialSelectionView>());
        var table = new MaterialTable(window, view, view.FindControl<ListBox>("MaterialEntries")!);
        table.Arrange(width, height);
        return table;
    }

    private static void AssertMaterialAligned(MaterialTable table, string state, double scaling = 1)
    {
        double Tolerance = ToleranceAt(scaling);
        var view = table.View;
        var header = table.Header;
        var row = table.List.GetVisualDescendants().OfType<MaterialTableColumns>().First(c => c.Name != "MaterialTableHeader" && c.IsEffectivelyVisible && c.Bounds.Height > 0);

        // The band spans the table; the heading grid is the row grid: same left edge, same width, same columns.
        var band = header.GetVisualAncestors().OfType<Border>().Last(b => table.List.IsVisualAncestorOf(b));
        Assert.Equal(0, band.TranslatePoint(default, table.List)!.Value.X, Tolerance);
        Assert.Equal(table.List.Bounds.Width, band.Bounds.Width, Tolerance);
        Assert.True(Math.Abs(Left(header, view) - Left(row, view)) <= Tolerance, $"{state}: heading grid at {Left(header, view):F1}, row grid at {Left(row, view):F1}");
        Assert.True(Math.Abs(header.Bounds.Width - row.Bounds.Width) <= Tolerance, $"{state}: heading grid {header.Bounds.Width:F1} wide, row grid {row.Bounds.Width:F1}");
        for (int i = 0; i < header.ColumnDefinitions.Count; i++)
            Assert.True(Math.Abs(header.ColumnDefinitions[i].ActualWidth - row.ColumnDefinitions[i].ActualWidth) <= Tolerance,
                $"{state}: column {i} is {header.ColumnDefinitions[i].ActualWidth:F1} wide in the heading and {row.ColumnDefinitions[i].ActualWidth:F1} in the row");

        // The text itself: designation left edge, the right edges of the two right-aligned columns, the number column's left edge.
        var headings = header.Children.OfType<Control>().OrderBy(Grid.GetColumn).ToList();
        var name = row.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "MaterialRowName");
        Assert.True(Math.Abs(Left(headings[0], view) - Left(name, view)) <= Tolerance, $"{state}: designation heading {Left(headings[0], view):F1}, row {Left(name, view):F1}");
        var cells = row.Children.OfType<Control>().OrderBy(Grid.GetColumn).ToList();
        Assert.True(Math.Abs(Left(headings[1], view) - Left(cells[1], view)) <= Tolerance, $"{state}: number heading {Left(headings[1], view):F1}, row {Left(cells[1], view):F1}");
        Assert.True(Math.Abs(Right(headings[2], view) - Right(cells[2], view)) <= Tolerance, $"{state}: modulus heading {Right(headings[2], view):F1}, row {Right(cells[2], view):F1}");
        Assert.True(Math.Abs(Right(headings[3], view) - Right(cells[3], view)) <= Tolerance, $"{state}: strength heading {Right(headings[3], view):F1}, row {Right(cells[3], view):F1}");
    }

    [Theory]
    [InlineData(1300, 800)]
    [InlineData(1100, 300)]
    [InlineData(1700, 400)]
    public async Task TheMaterialHeadingsStandOverTheCellsOfTheRowsWithAndWithoutAScrollbar(int width, int height)
    {
        using var environment = new DesktopControlEnvironment();
        var table = await OpenMaterials(width, height);
        bool scrolls = table.Scroll.Extent.Height > table.Scroll.Viewport.Height + 0.5;
        // The scrollbar of this list always takes its space from the rows; the heading follows the viewport.
        if (scrolls) Assert.True(table.Scroll.Bounds.Width - table.Scroll.Viewport.Width > 8);
        else Assert.Equal(table.Scroll.Bounds.Width, table.Scroll.Viewport.Width, 0.5);
        AssertMaterialAligned(table, $"{width}×{height}, {(scrolls ? "with" : "without")} scrollbar");
        table.Window.Close();
    }

    [Theory]
    [InlineData("de-DE", 1.0, 800)]
    [InlineData("en-US", 1.0, 300)]
    [InlineData("de-DE", 1.25, 300)]
    [InlineData("en-US", 1.5, 800)]
    [InlineData("de-DE", 2.0, 300)]
    public async Task TheMaterialHeadingsStayAlignedInBothLanguagesAndAtEveryScaling(string language, double scaling, int height)
    {
        using var language_ = new UiCultureScope(language);
        using var environment = new DesktopControlEnvironment(scaling);
        var table = await OpenMaterials(1100, height);
        AssertMaterialAligned(table, $"{language}, scaling {scaling}, height {height}", scaling);
        table.Window.Close();
    }
}
