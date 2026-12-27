using Avalonia;
using Avalonia.Media;
using Xunit;

namespace SpanDraft.Tests;

[CollectionDefinition("Avalonia", DisableParallelization = true)]
public sealed class AvaloniaCollection : ICollectionFixture<SchematicRenderingFixture>;

public sealed class SchematicRenderingFixture
{
    public SchematicRenderingFixture()
    {
        AppBuilder.Configure<Application>()
            // Initialize runtime services and the real Skia text/geometry backend
            // shared by measurement and recorded drawing tests, without windows.
            .UseWindowingSubsystem(() => { }, "Schematic rendering tests")
            .UseStandardRuntimePlatformSubsystem().UseSkia().UseHarfBuzz().SetupWithoutStarting();
        // One font manager for the process, as in the application. It is created on first use in the current scope, and the
        // HarfBuzz faces of one that is dropped with the scope of a test are never released.
        _ = FontManager.Current;
    }
}
