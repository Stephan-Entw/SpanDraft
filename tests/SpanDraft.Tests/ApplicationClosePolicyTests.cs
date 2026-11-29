using Avalonia.Controls;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Workspaces;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class ApplicationClosePolicyTests
{
    [Theory]
    [InlineData(WindowCloseReason.OSShutdown, false, false, nameof(PlatformClose.SystemShutdown))]
    [InlineData(WindowCloseReason.OSShutdown, false, true, nameof(PlatformClose.SystemShutdown))]
    [InlineData(WindowCloseReason.ApplicationShutdown, false, false, nameof(PlatformClose.UserQuit))]
    [InlineData(WindowCloseReason.ApplicationShutdown, false, true, nameof(PlatformClose.SystemShutdown))]
    [InlineData(WindowCloseReason.ApplicationShutdown, true, false, nameof(PlatformClose.None))]
    [InlineData(WindowCloseReason.ApplicationShutdown, true, true, nameof(PlatformClose.None))]
    [InlineData(WindowCloseReason.OSShutdown, true, true, nameof(PlatformClose.None))]
    [InlineData(WindowCloseReason.WindowClosing, false, true, nameof(PlatformClose.None))]
    [InlineData(WindowCloseReason.OwnerWindowClosing, false, false, nameof(PlatformClose.None))]
    [InlineData(WindowCloseReason.Undefined, false, true, nameof(PlatformClose.None))]
    public void PlatformClosesAreClassifiedByReasonOriginAndPlatform(WindowCloseReason reason, bool programmatic, bool windows, string expected)
    {
        var files = new Files();
        var startup = new DesktopStartupContext(files, new LocalSettingsStore(files, "settings"), UserSettings.Default)
        {
            StateStores = DesktopStateStores.InDirectory(files, TestPath("state"))
        };
        var coordinator = new ApplicationCloseCoordinator(new DesktopApplicationHost(startup), windows);
        Assert.Equal(Enum.Parse<PlatformClose>(expected), coordinator.Classify(reason, programmatic));
    }
}
