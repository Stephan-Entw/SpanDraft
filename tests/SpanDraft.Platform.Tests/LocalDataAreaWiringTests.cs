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

    /// <summary>The election lock, instance metadata and IPC endpoint follow the data area, so an isolated area never reaches a regular instance.</summary>
    [Fact]
    public void DifferentDataAreasHaveSeparateElectionsAndEndpoints()
    {
        string a = Path.Combine(Path.GetTempPath(), "spandraft-scope-a-" + Guid.NewGuid().ToString("N"));
        string b = Path.Combine(Path.GetTempPath(), "spandraft-scope-b-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var first = PrimaryInstance.TryAcquire(new DataScope(a));
            using var second = PrimaryInstance.TryAcquire(new DataScope(b));
            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.NotEqual(first.Metadata.Endpoint, second.Metadata.Endpoint);
            Assert.StartsWith(a, new DataScope(a).LockPath);
            Assert.Null(PrimaryInstance.TryAcquire(new DataScope(a)));
        }
        finally
        {
            foreach (string dir in new[] { a, b }) if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
