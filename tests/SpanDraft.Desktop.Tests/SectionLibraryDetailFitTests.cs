using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The tallest detail pane (angle section, two-line name) fits a 1297 × 798 window without scrolling.</summary>
[Collection("Avalonia")]
public sealed class SectionLibraryDetailFitTests
{
    [Fact]
    public async Task AnAngleSectionWithATwoLineNameFitsWithoutScrolling()
    {
        static Length Mm(double v) => Length.FromMillimeters(v);
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(), services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        await main.SaveSectionAsync(new("Winkelprofil 120 × 100 × 8 mm (r = 10 mm)", new AngleSectionGeometry(Mm(120), Mm(100), Mm(8), Mm(10))));
        main.OpenLibrary(true);
        var vm = (SectionLibraryViewModel)main.CurrentViewModel;
        foreach (var header in vm.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) vm.ToggleBlock(header.BlockKey);
        vm.SelectedRow = vm.Rows.First(r => r.Choice is not null);
        var view = new SectionLibraryView { DataContext = vm };
        var window = new Window { Content = view, Width = 1297, Height = 798 };
        window.Show();
        for (int i = 0; i < 8; i++)
        { Dispatcher.UIThread.RunJobs(); window.Measure(new Size(1297, 798)); window.Arrange(new Rect(0, 0, 1297, 798)); view.UpdateLayout(); }
        var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().Single(c => c.Name == "DetailScroll");
        var drawing = view.GetVisualDescendants().OfType<SpanDraft.Desktop.Controls.SectionPreviewControl>().Single(c => c.Name == "Drawing");
        Assert.True(drawing.Bounds.Height >= 182, $"drawing {drawing.Bounds.Height}");
        Assert.True(scroll.Extent.Height <= scroll.Viewport.Height, $"viewport {scroll.Viewport.Height} extent {scroll.Extent.Height}");
        window.Close();
    }
}
