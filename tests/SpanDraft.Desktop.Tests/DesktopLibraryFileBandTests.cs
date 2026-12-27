using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The library file band, menu, review dialog and version history in the real templates: bound, placed and not clipped.</summary>
[Collection("Avalonia")]
public sealed class DesktopLibraryFileBandTests
{
    [Theory]
    [InlineData("de-DE", 1100, 650, true)] [InlineData("en-US", 1100, 650, true)]
    [InlineData("de-DE", 1300, 800, false)] [InlineData("en-US", 1300, 800, false)]
    public async Task ADamagedLibraryShowsItsBandBetweenHeaderAndContentWithItsWaysOut(string culture, int width, int height, bool sections)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var (window, main) = await Shell(width, height, damaged: sections ? "sections" : "materials");
        if (sections) main.ProfilesCommand.Execute(null); else main.MaterialsCommand.Execute(null);
        Arrange(window, width, height);
        Control page = sections ? Visible<SectionLibraryView>(window) : Visible<MaterialSelectionView>(window);

        var band = page.Part<Border>("Band");
        Assert.True(band.IsEffectivelyVisible);
        var bandRect = In(band, window);
        var header = page.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("workspaceHeader"));
        Assert.Equal(In(header, window).Bottom, bandRect.Top, 0.5);
        Assert.Equal(In(header, window).Width, bandRect.Width, 0.5);
        // The busiest state: a restore of the offered version, more versions and the folder.
        var visible = new[] { "BandRestore", "BandHistory", "BandFolder" };
        foreach (var name in visible)
        {
            var button = page.Part<Button>(name);
            Assert.True(button.IsEffectivelyVisible, name);
            Assert.True(bandRect.Contains(In(button, window)), name);
        }
        foreach (var name in new[] { "BandReview", "BandReload", "BandStartEmpty" }) Assert.False(page.Part<Button>(name).IsEffectivelyVisible, name);
        var message = page.Part<TextBlock>("BandMessage");
        Assert.True(bandRect.Contains(In(message, window)));
        Assert.True(message.TextLayout.Width <= message.Bounds.Width + 0.5);
        Assert.True(In(message, window).Right <= In(page.Part<Button>(visible[0]), window).Left);
        // The buttons share one row and one height.
        var rects = visible.Select(n => In(page.Part<Button>(n), window)).ToArray();
        Assert.All(rects, r => Assert.Equal(rects[0].Top, r.Top, 0.5));
        // The file menu sits in the page header with the page actions.
        var menu = page.Part<Button>("LibraryFileMenuButton");
        Assert.True(menu.IsEffectivelyVisible); Assert.True(In(header, window).Contains(In(menu, window)));
        // It holds the actions on the file of this library; the folder of both libraries is a setting.
        var items = ((MenuFlyout)menu.Flyout!).Items.OfType<MenuItem>().Where(i => i.Name != "MenuImportDrawings" || sections).Select(i => i.Header);
        Assert.Equal(new[] { Strings.LibraryImportMenu }.Concat(sections ? [Strings.LibraryImportDrawingsMenu] : [])
            .Concat([Strings.LibraryExportMenu, Strings.LibraryReload, Strings.LibraryVersionHistory]), items);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AHealthyLibraryShowsNoBandButKeepsItsFileMenu(bool sections)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope("de-DE");
        var (window, main) = await Shell(1300, 800, damaged: null);
        if (sections) main.ProfilesCommand.Execute(null); else main.MaterialsCommand.Execute(null);
        Arrange(window, 1300, 800);
        Control page = sections ? Visible<SectionLibraryView>(window) : Visible<MaterialSelectionView>(window);
        Assert.False(page.Part<LibraryFileBand>("FileBand").IsVisible);
        Assert.True(page.Part<Button>("LibraryFileMenuButton").IsEffectivelyVisible);
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void TheReviewDialogListsEveryRestoredGroupWithItsSectionsWithoutClipping(string culture)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var read = SectionLibraryCodec.Read(Encoding.UTF8.GetBytes("""
            { "format": "SpanDraft.SectionLibrary", "formatVersion": 2, "groups": [], "entries": [
              { "name": "T1", "group": "Träger", "section": { "type": "circle", "diameter": 0.03 } },
              { "name": "T2", "group": "träger", "section": { "type": "circle", "diameter": 0.04 } },
              { "name": "A1", "group": "Achsen", "section": { "type": "circle", "diameter": 0.05 } } ] }
            """));
        var model = new SectionLibraryReviewModel((SectionLibraryReview)read.Review!);
        var view = new SectionLibraryReviewView { DataContext = model };
        var window = new Window { Content = view, Width = 520, SizeToContent = SizeToContent.Height };
        window.Show();
        window.Measure(new Size(520, double.PositiveInfinity)); window.Arrange(new Rect(window.DesiredSize));
        Dispatcher.UIThread.RunJobs();

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
        foreach (var expected in model.Groups.SelectMany(g => new[] { g.Heading, g.Members }.Concat(g.Spellings is { } s ? [s] : [])))
            Assert.Contains(texts, t => t.Text == expected);
        Assert.Equal(2, model.Groups.Count);
        var viewRect = new Rect(view.Bounds.Size);
        foreach (var text in texts)
        {
            Assert.True(text.TextLayout.Width <= text.Bounds.Width + 0.5, text.Text);
            Assert.True(viewRect.Contains(In(text, view)), text.Text);
        }
        window.Close();
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void TheVersionHistoryShowsEveryColumnOfEveryVersionWithoutClipping(string culture)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var items = new[]
        {
            new LibraryVersionHistoryModel.Item(Version(3), "17.12.2026 15:42", Strings.LibraryVersionRestored, Strings.LibraryEntriesSections.Replace("{0}", "120"), Strings.LibraryVersionCurrent, false),
            new LibraryVersionHistoryModel.Item(Version(2), "16.12.2026 09:05", Strings.LibraryVersionDamaged, "", null, false),
            new LibraryVersionHistoryModel.Item(Version(1), "01.12.2026 18:30", Strings.LibraryVersionExisting, Strings.LibraryEntriesSectionsOne, Strings.LibraryVersionNeedsReview, true)
        }.Concat(new[] { Strings.LibraryVersionChecking, Strings.LibraryVersionUnconfirmed, Strings.LibraryVersionIsDamaged, Strings.LibraryVersionForeign, Strings.LibraryVersionNewer,
            Strings.LibraryVersionAltered, Strings.LibraryVersionInaccessible }.Select(status => new LibraryVersionHistoryModel.Item(Version(1), "01.12.2026 18:30", Strings.LibraryVersionSaved, "", status, false))).ToArray();
        var model = new LibraryVersionHistoryModel(Strings.LibraryHistoryTitle, Strings.LibraryVersionsIncomplete, items, true, null);
        var view = new LibraryVersionHistoryView { DataContext = model };
        var window = new Window { Content = view, Width = 680, SizeToContent = SizeToContent.Height };
        window.Show();
        window.Measure(new Size(680, double.PositiveInfinity)); window.Arrange(new Rect(window.DesiredSize));
        Dispatcher.UIThread.RunJobs();

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).ToList();
        foreach (var expected in items.SelectMany(i => new[] { i.When, i.Reason, i.Entries, i.Status }).Where(t => !string.IsNullOrEmpty(t)).Append(model.Notice))
            Assert.Contains(texts, t => t.Text == expected);
        var viewRect = new Rect(view.Bounds.Size);
        foreach (var text in texts)
        {
            Assert.True(text.TextLayout.Width <= text.Bounds.Width + 0.5, text.Text);
            Assert.True(viewRect.Contains(In(text, view)), text.Text);
        }
        // Every value stands below its heading, whether or not the row has a status: left-aligned ones start and the
        // right-aligned content ends in one line.
        var headings = view.FindControl<Border>("HistoryHeader")!.GetVisualDescendants().OfType<TextBlock>().ToArray();
        Assert.Equal([Strings.LibraryHistoryWhen, Strings.LibraryHistoryReason, Strings.LibraryHistoryEntries, Strings.LibraryHistoryStatus], headings.Select(h => h.Text));
        foreach (var row in view.GetVisualDescendants().OfType<ListBoxItem>())
        {
            var cells = row.GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.Equal(4, cells.Length);
            for (int i = 0; i < 4; i++)
                if (cells[i].IsVisible) Assert.Equal((In(headings[i], view).Left, In(headings[i], view).Right), (In(cells[i], view).Left, In(cells[i], view).Right));
        }
        string directory = Path.Combine(AppContext.BaseDirectory, "TestResults", "library"); Directory.CreateDirectory(directory);
        using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(1360, (int)window.Bounds.Height * 2), new Vector(192, 192)))
        { bitmap.Render(window); bitmap.Save(Path.Combine(directory, $"history-{culture}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); }
        window.Close();
    }

    private static LibraryVersion Version(long sequence) =>
        new($"v{sequence}", sequence, new DateTime(2026, 12, (int)sequence, 8, 0, 0, DateTimeKind.Utc), LibraryVersionReason.Saved, false, LibraryVersionStatus.Intact, 1);

    private static T Visible<T>(Window window) where T : Control =>
        window.GetVisualDescendants().OfType<T>().First(v => v.IsEffectivelyVisible);

    private static async Task<(Window Window, MainWindowViewModel Main)> Shell(int width, int height, string? damaged)
    {
        var files = new Files();
        if (damaged is not null)
        {
            files.Data[damaged] = Encoding.UTF8.GetBytes("{");
            // An intact version the damaged library offers to restore.
            byte[] intact = damaged == "sections" ? SectionLibraryCodec.Serialize(new UserSectionLibrary()) : MaterialLibraryCodec.Serialize(new UserMaterialLibrary());
            string sum = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(intact))[..16];
            files.Data[Path.Combine("Backups", damaged, $"00000001_20261201T080000000Z_{sum}_saved")] = intact;
        }
        var main = new MainWindowViewModel(files: files, services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        var shell = new MainWindow(); var content = shell.Content; shell.Content = null;
        var window = new Window { Content = content, DataContext = main, Width = width, Height = height };
        foreach (var template in shell.DataTemplates) window.DataTemplates.Add(template);
        window.Show(); Arrange(window, width, height);
        return (window, main);
    }

    private static Rect In(Visual visual, Visual root) => new Rect(visual.Bounds.Size).TransformToAABB(visual.TransformToVisual(root)!.Value);

    private static void Arrange(Window window, int width, int height)
    {
        window.ApplyTemplate();
        for (int i = 0; i < 3; i++)
        {
            window.Measure(new Size(width, height)); window.Arrange(new Rect(0, 0, width, height));
            var content = (Control)window.Content!;
            content.InvalidateMeasure(); content.Measure(new Size(width, height));
            content.InvalidateArrange(); content.Arrange(new Rect(0, 0, width, height));
            Dispatcher.UIThread.RunJobs();
        }
    }
}
