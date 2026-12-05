using Avalonia.Controls;
using Avalonia.Interactivity;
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
