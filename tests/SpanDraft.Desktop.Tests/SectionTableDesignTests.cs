using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The section table: full-width heading band, quiet column headings, weighted group headings, Normal data and rows that fill the table.</summary>
[Collection("Avalonia")]
public sealed class SectionTableDesignTests
{
    [Fact]
    public async Task TheSectionTableFollowsTheTokensFromHeadingBandToRows()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        Assert.Null(await main.SaveSectionAsync(new("Plate", new RectangleSectionGeometry(M(.1), M(.02)))));
        Assert.Null(await main.SaveSectionAsync(new("Round bar", new CircleSectionGeometry(M(.05)))));
        main.OpenLibrary(true);
        var library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        foreach (var header in library.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) library.ToggleBlock(header.BlockKey);
        var view = new SectionLibraryView { DataContext = library };
        var window = new Window { Content = view };
        window.Show();
        ArrangeSection(window, 1300, 800);

        var columns = view.FindControl<Grid>("ColumnHeader")!;
        var band = Assert.IsType<Border>(columns.Parent);
        Assert.Equal(TableTokenTests.Resource("TableHeaderHeight"), band.Bounds.Height);
        Assert.Equal(TableTokenTests.ColorOf("TableHeaderBackground"), Assert.IsAssignableFrom<ISolidColorBrush>(band.Background).Color);
        // The band starts at the left edge and reaches the right edge of the list area.
        var list = view.FindControl<ListBox>("SectionEntries")!;
        Assert.Equal(0, band.TranslatePoint(default, list)!.Value.X, 0.5);
        Assert.Equal(list.Bounds.Width, band.Bounds.Width, 0.5);

        var headings = columns.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(headings);
        Assert.All(headings, t =>
        {
            Assert.Equal(FontWeight.Normal, t.FontWeight);
            Assert.Equal(TableTokenTests.ColorOf("TableHeaderForeground"), Assert.IsAssignableFrom<ISolidColorBrush>(t.Foreground).Color);
        });

        var groups = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("tableGroup") && t.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(groups);
        Assert.All(groups, t =>
        {
            Assert.Equal(FontWeight.Medium, t.FontWeight);
            Assert.Equal(TableTokenTests.ColorOf("TableGroupForeground"), Assert.IsAssignableFrom<ISolidColorBrush>(t.Foreground).Color);
        });
        var names = library.Rows.Where(r => !r.IsHeader).Select(r => r.DisplayName).ToHashSet();
        var entries = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { } x && names.Contains(x)).ToList();
        Assert.Equal(names.Count, entries.Count);
        Assert.All(entries, t => Assert.True(t.FontWeight < groups[0].FontWeight, "A data name is lighter than a group heading."));
        Assert.All(list.GetVisualDescendants().OfType<ListBoxItem>().Where(i => !i.Classes.Contains("header")),
            i => Assert.True(i.Bounds.Height >= (double)TableTokenTests.Resource("TableRowHeight")));
        // Rows and their selection fill the table from edge to edge (no inset, no rounded corners); the text is inset by padding.
        var rows = list.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.IsEffectivelyVisible && i.Bounds.Height > 0).ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, i =>
        {
            Assert.Equal(0, i.TranslatePoint(default, list)!.Value.X, 0.5);
            Assert.Equal(list.Bounds.Width, i.Bounds.Width, 0.5);
            var presenter = i.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
            Assert.Equal(TableTokenTests.Resource("TableRowCornerRadius"), presenter.CornerRadius);
        });
        window.Close();
    }
}
