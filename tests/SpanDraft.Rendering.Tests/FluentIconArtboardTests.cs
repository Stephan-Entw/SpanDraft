using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

// Control rendering must stay on the owning Avalonia dispatcher thread.
#pragma warning disable xUnit1031
namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class FluentIconArtboardTests : ProjectReportTestSupport
{
    [Fact]
    public void NoIconOfTheMainWindowIsCutOffByItsArtboard()
    {
        var (main, files) = Open(ReportTestProjects.Create(true));
        var (window, _) = ShowReportWorkspace(main, files);
        try
        {
            Assert.True(main.CloseReport()); Dispatcher.UIThread.RunJobs();
            window.Measure(new(1250, 800)); window.Arrange(new Rect(0, 0, 1250, 800)); Dispatcher.UIThread.RunJobs();
            var icons = window.GetVisualDescendants().OfType<PathIcon>()
                .Where(icon => icon.IsEffectivelyVisible && icon.Classes.Contains("fluentIcon")).ToArray();
            Assert.Contains(icons, icon => icon.FindAncestorOfType<Button>()?.Name == "ReportButton");
            Assert.All(icons, icon =>
            {
                var path = Assert.Single(icon.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>());
                var ink = path.Data!.Bounds;
                Assert.True(ink.Right <= path.Width + .01 && ink.Bottom <= path.Height + .01,
                    $"{icon.FindAncestorOfType<Button>()?.Name}: {ink} exceeds {path.Width}x{path.Height}");
            });
        }
        finally { window.Close(); }
    }
}
