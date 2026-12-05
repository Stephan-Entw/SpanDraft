using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using System.Diagnostics;
using System.Text;
using SpanDraft.Import;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class CadImportPreviewTests
{
    [Fact]
    public void AutomaticImportReconcilesPlaneInOneRunAndClearsPreviousResults()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        const string header = "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|";
        const string outer = "0|LWPOLYLINE|5|100|100|AcDbEntity|8|0|100|AcDbPolyline|90|4|70|1|38|2000|" +
            "10|-7.8000000000286|20|34.949988053412196|10|-30|20|34.949988053412196|10|-30|20|0|10|-7.8000000000286|20|0|";
        const string inner = "0|LWPOLYLINE|5|101|100|AcDbEntity|8|0|100|AcDbPolyline|90|4|70|1|38|2000.000000000009|" +
            "10|-18.34684788823017|20|14.23223716722237|42|-0.4297215771585148|" +
            "10|-18.72184432919675|20|14.45326059012814|10|-19|20|14.9|10|-17|20|14.9|";
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes((header + outer + inner + "0|ENDSEC|0|EOF|").Replace('|', '\n')));
        var drawing = CadReaders.CreateDefault().Read(stream, CadFormat.Dxf, TestContext.Current.CancellationToken);
        Assert.NotNull(drawing.Document);
        Complete(window.LoadDrawingAsync(drawing));
        var canvas = Assert.Single(window.GetLogicalDescendants().OfType<CadPreviewCanvas>());
        canvas.Selected.UnionWith(drawing.Document.Entities.Select(entity => new ImportEntityId(entity.Id)));
        var run = window.PrepareAsync();
        Assert.True(Assert.Single(window.GetLogicalDescendants().OfType<ProgressBar>()).IsVisible);
        Assert.True(window.PrepareAsync().IsCompletedSuccessfully);
        Complete(run);
        Assert.DoesNotContain("Nutzerentscheidung erforderlich", ResultText(window));
        Assert.False(ButtonWith(window, "Geometrische Änderungen bestätigen").IsEnabled);
        Assert.Contains("XY-Ebenen vereinigt", ResultText(window));
        Assert.Contains("Zeichnungseinheit unbekannt", ResultText(window));
        Assert.Contains("Import vollständig verifiziert", ResultText(window));
        Assert.Contains("Löcher: 1", ResultText(window));
        Assert.Matches(@"[1-9]\d* approximierte Segmente", ResultText(window));

        var tolerance = Assert.Single(window.GetLogicalDescendants().OfType<TextBox>(), box => box.Text == "0,01");
        tolerance.Text = "ungültig";
        Assert.DoesNotContain("Iyz =", ResultText(window));
        Complete(window.PrepareAsync());
        Assert.Contains("positiv und endlich", ResultText(window));
        window.Close();
    }

    [Fact]
    public void ConfirmedConnectionsUseTheCurrentToleranceAndAreInvalidatedOnScaleChange()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        const string header = "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|";
        string[] lines =
        [
            Line("100", "0", "0", "4", "0"),
            Line("101", "4", "0", "4", "4"),
            Line("102", "4", "4", "0", "4"),
            Line("103", "0", "4", "0", "0.00005"),
        ];
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes((header + string.Concat(lines) + "0|ENDSEC|0|EOF|").Replace('|', '\n')));
        var drawing = CadReaders.CreateDefault().Read(stream, CadFormat.Dxf, TestContext.Current.CancellationToken);
        Assert.NotNull(drawing.Document);
        Complete(window.LoadDrawingAsync(drawing));
        Assert.Single(window.GetLogicalDescendants().OfType<CadPreviewCanvas>()).Selected.UnionWith(
            drawing.Document.Entities.Select(entity => new ImportEntityId(entity.Id)));
        var stopped = window.PrepareAsync();
        ButtonWith(window, "Abbrechen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Complete(stopped);
        Assert.Contains("Import abgebrochen", ResultText(window));

        Complete(window.PrepareAsync());
        var confirm = ButtonWith(window, "Geometrische Änderungen bestätigen");
        Assert.True(confirm.IsEnabled);
        Assert.Contains("1 Reparaturen vorgeschlagen", ResultText(window));
        confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitUntil(() => ButtonWith(window, "Querschnitt automatisch aufbereiten").IsEnabled);
        Assert.Contains("Import vollständig verifiziert", ResultText(window));
        var scale = Assert.Single(window.GetLogicalDescendants().OfType<TextBox>(), box => box.Text == "1:1");
        scale.Text = "1:2";
        Assert.DoesNotContain("Iyz =", ResultText(window));
        Assert.Contains("Außenabmessungen aus Vorschau (ca.): 8 × 8 mm", ResultText(window));
        var units = Assert.Single(window.GetLogicalDescendants().OfType<ComboBox>(),
            combo => combo.Items.OfType<string>().Contains("inch"));
        units.SelectedIndex = 1;
        Assert.Contains("Außenabmessungen aus Vorschau (ca.): 80 × 80 mm", ResultText(window));
        units.SelectedIndex = 0;
        scale.Text = "1:0";
        Assert.DoesNotContain("Außenabmessungen aus Vorschau", ResultText(window));
        Complete(window.PrepareAsync());
        Assert.Contains("gültiges positives Verhältnis", ResultText(window));
        Assert.DoesNotContain("Import vollständig verifiziert", ResultText(window));

        scale.Text = "1:2";
        var stale = window.PrepareAsync();
        scale.Text = "2:1";
        Complete(stale);
        Assert.DoesNotContain("Import vollständig verifiziert", ResultText(window));
        Assert.DoesNotContain("Reparaturen vorgeschlagen", ResultText(window));
        Assert.Contains("Außenabmessungen aus Vorschau (ca.): 2 × 2 mm", ResultText(window));
        Complete(window.PrepareAsync());
        Assert.Contains("1 Reparaturen vorgeschlagen", ResultText(window));
        Assert.DoesNotContain("Iyz =", ResultText(window));
        Assert.Single(window.GetLogicalDescendants().OfType<CadPreviewCanvas>()).ResetSelection();
        Assert.DoesNotContain("Außenabmessungen aus Vorschau", ResultText(window));
        window.Close();

        static string Line(string handle, string x1, string y1, string x2, string y2) =>
            $"0|LINE|5|{handle}|100|AcDbEntity|8|0|100|AcDbLine|10|{x1}|20|{y1}|30|0|11|{x2}|21|{y2}|31|0|";
    }

    private static Button ButtonWith(CadImportPreviewWindow window, string label) =>
        Assert.Single(window.GetLogicalDescendants().OfType<Button>(), b => Equals(b.Content, label));

    private static string ResultText(CadImportPreviewWindow window) =>
        string.Join("\n", window.GetLogicalDescendants().OfType<TextBlock>().Where(b => b.IsVisible).Select(b => b.Text));

    private static void Complete(Task task)
    {
        WaitUntil(() => task.IsCompleted);
        Assert.True(task.IsCompletedSuccessfully, task.Exception?.ToString());
    }

    private static void WaitUntil(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
        Assert.True(done(), "The background CAD operation did not complete.");
    }

    [Fact]
    public void MenuOpensOneModelessPreviewAndReopensAfterClose()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var startup = new DesktopStartupContext(files, new LocalSettingsStore(files, "settings"), UserSettings.Default);
        var main = HostWithLaunchArguments(startup, []).Workspaces.CreateInitial().Window;
        DesktopControlEnvironment.ShowInitialized(main);
        var item = main.FindControl<MenuItem>("CadImportPreviewMenuItem")!;
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        var first = Assert.IsType<CadImportPreviewWindow>(Assert.Single(main.OwnedWindows));
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Same(first, Assert.Single(main.OwnedWindows));
        first.Close();
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.IsType<CadImportPreviewWindow>(Assert.Single(main.OwnedWindows));
        main.Close();
    }
}
