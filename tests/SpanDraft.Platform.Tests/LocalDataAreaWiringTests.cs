using SpanDraft.Desktop;
using SpanDraft.Desktop.Activation;
using SpanDraft.Desktop.Persistence;
using Xunit;

namespace SpanDraft.Platform.Tests;

public sealed class LocalDataAreaWiringTests
{
    [Fact]
    public void InstanceManagementAndEveryLocalStoreUseTheOneDataArea()
    {
        string area = LocalDataArea.Directory;
        var files = new ProjectFileStore();
        var stores = DesktopStateStores.Local(files);
        Assert.Equal(area, DataScope.Local().Directory);
        Assert.Equal(Path.Combine(area, "settings.json"), LocalSettingsStore.Local(files).FilePath);
        Assert.Equal(Path.Combine(area, "material-library.json"), stores.Materials.FilePath);
        Assert.Equal(Path.Combine(area, "section-library.json"), stores.Sections.FilePath);
        Assert.Equal(Path.Combine(area, "recent-projects.json"), stores.Recents.FilePath);
        var recovery = Assert.IsType<FileRecoveryStorage>(stores.Recovery);
        Assert.Equal(Path.Combine(area, RecoverySlot.LegacyProjectFileName), recovery.PathOf(RecoverySlot.LegacyProject));
    }
}
