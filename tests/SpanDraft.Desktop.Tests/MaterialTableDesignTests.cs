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

/// <summary>The material table follows the same tokens and the same table design as the section table.</summary>
[Collection("Avalonia")]
public sealed class MaterialTableDesignTests
{
    [Fact]
    public async Task TheMaterialTableUsesTheSameTokensAndTheSameFullWidthHeadingBandAsTheSectionTable()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(), services: TestServices.Create(materialStore: new(files, "materials")));
        main.NewCommand.Execute(null);
        await main.Services.InitializeAsync();
        main.Setup.SelectedMaterial = main.BuiltInMaterials!.All[0];
        var window = new Window { Content = new ProjectSetupView { DataContext = main.Setup }, Width = 1300, Height = 800 };
        window.Show();
        main.Setup.ShowMaterials();
        ArrangeSection(window, 1300, 800);
        var view = Assert.Single(window.GetVisualDescendants().OfType<MaterialSelectionView>());
        var list = view.FindControl<ListBox>("MaterialEntries")!;

        var columns = Assert.Single(list.GetVisualDescendants().OfType<SpanDraft.Desktop.Controls.MaterialTableColumns>(), c => c.Name == "MaterialTableHeader");
        var band = columns.GetVisualAncestors().OfType<Border>().Last(b => b.IsVisualAncestorOf(columns) && list.IsVisualAncestorOf(b));
        Assert.Equal(TableTokenTests.ColorOf("TableHeaderBackground"), Assert.IsAssignableFrom<ISolidColorBrush>(band.Background).Color);
        Assert.True(band.Bounds.Height >= (double)TableTokenTests.Resource("TableHeaderHeight"));
        // Full width: the band starts at the left edge of the list and reaches its right edge, no inset on either side.
        Assert.Equal(0, band.TranslatePoint(default, list)!.Value.X, 0.5);
        Assert.Equal(list.Bounds.Width, band.Bounds.Width, 0.5);

        var headings = columns.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text) || t.IsEffectivelyVisible && t.Inlines?.Count > 0).ToList();
        Assert.NotEmpty(headings);
        Assert.All(headings, t =>
        {
            Assert.Equal(FontWeight.Normal, t.FontWeight);
            Assert.Equal(TableTokenTests.ColorOf("TableHeaderForeground"), Assert.IsAssignableFrom<ISolidColorBrush>(t.Foreground).Color);
        });
        var groups = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("tableGroup") && t.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(groups);
        Assert.All(groups, t => Assert.Equal(FontWeight.Medium, t.FontWeight));
        var names = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "MaterialRowName" && t.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(names);
        Assert.All(names, t => Assert.True(t.FontWeight < FontWeight.Medium));
        Assert.All(list.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.IsEffectivelyVisible && i.Bounds.Height > 0 && !i.GetVisualDescendants().OfType<Button>().Any()),
            i => Assert.True(i.Bounds.Height >= (double)TableTokenTests.Resource("TableRowHeightRich") - 0.5));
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
